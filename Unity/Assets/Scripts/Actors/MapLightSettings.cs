using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using Hp2.Packages;
using UnityEngine;

namespace Hp2.Actors
{
    public static class LightPalette
    {
        // Engine.FGetHSV interpolates around a three-sector wheel. Saturation 255 yields white.
        public static Color Color(byte hue, byte saturation, byte brightness)
        {
            float sector = hue / 85f;
            var wheel = hue <= 85 ? new Color(1f - sector, sector, 0f) :
                        hue <= 170 ? new Color(0f, 2f - sector, sector - 1f) :
                        new Color(sector - 2f, 0f, (255 - hue) / 84f);
            float value = brightness * (1.4f / 255f);
            float scale = Mathf.Clamp01(.7f * value / (Mathf.Sqrt(value) + .01f));
            var result = UnityEngine.Color.Lerp(wheel, UnityEngine.Color.white, saturation / 255f) * scale;
            result.a = 1f;
            return result;
        }
    }

    public sealed class MapLightSettings
    {
        private sealed class Cache
        {
            public readonly Dictionary<PackageExport, ActorProperties> Actors = new Dictionary<PackageExport, ActorProperties>();
            public readonly Dictionary<PackageExport, ActorProperties> Classes = new Dictionary<PackageExport, ActorProperties>();
            public readonly Dictionary<string, UnrealPackage> Packages = new Dictionary<string, UnrealPackage>(StringComparer.OrdinalIgnoreCase);
            public readonly Dictionary<string, PackageExport> Types = new Dictionary<string, PackageExport>(StringComparer.OrdinalIgnoreCase);
        }

        private static readonly ConditionalWeakTable<UnrealPackage, Cache> Maps = new ConditionalWeakTable<UnrealPackage, Cache>();
        private static readonly string[] VendorNumberNames = {
            "nPriceNimbus2001", "nPriceQArmor", "nPriceWBark", "nPriceFMucus",
            "nPriceBronzeCardsMin", "nPriceBronzeCardsMax", "nPriceSilverCardsMin", "nPriceSilverCardsMax",
            "nFMucusInventoryMin", "nFMucusInventoryMax", "nWBarkInventoryMin", "nWBarkInventoryMax"
        };
        private readonly Cache cache;
        private readonly UnrealPackage map;

        public MapLightSettings(UnrealPackage map)
        {
            this.map = map;
            cache = Maps.GetValue(map, key => new Cache());
        }

        public ActorProperties Read(PackageExport actor)
        {
            if (cache.Actors.TryGetValue(actor, out var properties)) return properties;
            var defaults = Resolve(map, actor.ClassIndex);
            properties = defaults.WithMapLighting(map, actor);
            cache.Actors.Add(actor, properties);
            return properties;
        }

        private bool ResolveType(UnrealPackage owner, int reference, out UnrealPackage source, out PackageExport cls)
        {
            source = null;
            cls = null;
            if (reference == 0) return false;
            if (reference < 0)
            {
                var import = owner.Imports[-reference - 1];
                string packageName = owner.ObjectName(import.OuterIndex);
                if (!cache.Packages.TryGetValue(packageName, out source))
                {
                    if (Path.GetFileName(packageName) != packageName) return false;
                    string path = UnrealPackage.FindFile(Path.Combine(Path.GetDirectoryName(map.Path), "../System", packageName + ".u"));
                    source = path == null ? null : UnrealPackage.Open(path);
                    cache.Packages[packageName] = source;
                    if (source != null)
                        foreach (var type in source.Exports)
                            if (type.ClassIndex == 0) cache.Types[packageName + "." + type.Name] = type;
                }
                return source != null && cache.Types.TryGetValue(packageName + "." + import.Name, out cls);
            }
            if (reference > owner.Exports.Length) return false;
            source = owner;
            cls = owner.Exports[reference - 1];
            return true;
        }

        internal bool IsSubclassOf(UnrealPackage owner, int reference, string name)
        {
            var seen = new HashSet<PackageExport>();
            while (reference != 0)
            {
                if (!ResolveType(owner, reference, out var source, out var cls)) return false;
                if (cls.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) return true;
                if (!seen.Add(cls)) return false;
                owner = source;
                reference = cls.SuperIndex;
            }
            return false;
        }

        internal ActorProperties Resolve(UnrealPackage owner, int reference)
        {
            if (!ResolveType(owner, reference, out var source, out var cls)) return new ActorProperties();
            if (cache.Classes.TryGetValue(cls, out var existing)) return existing;
            var result = Resolve(source, cls.SuperIndex).CloneLighting();
            cache.Classes.Add(cls, result);
            if (cls.Name == "Trigger") result.TriggerClass = true;
            if (TaggedDefaults.TryBool(source, cls, "bThrownObjectDamage", out bool thrownDamage))
                result.ThrownObjectDamage = thrownDamage;
            if (cls.Name.Equals("SpawnThingy", StringComparison.OrdinalIgnoreCase))
            {
                if (TaggedDefaults.TryFloat(source, cls, "fVelocityModifier", out var multiplier))
                    result.SpawnVelocityMultiplier = multiplier;
                if (TaggedDefaults.TryFloat(source, cls, "fAdditionalZVelocity", out var extra))
                    result.SpawnExtraHeightVelocity = extra;
                if (TaggedDefaults.TryBool(source, cls, "bThrowItem", out var throws))
                    result.SpawnThrowsItem = throws;
                if (TaggedDefaults.TryBool(source, cls, "bDirectional", out var directional))
                    result.SpawnDirectional = directional;
                if (TaggedDefaults.TryBool(source, cls, "bKeepingTryingSpawnZOnly", out var vertical))
                    result.SpawnVerticalOnly = vertical;
            }
            if (cls.Name == "Mover") result.MoverClass = true;
            if (cls.Name.Equals("chestbronze", StringComparison.OrdinalIgnoreCase) ||
                cls.Name.Equals("BronzeCauldron", StringComparison.OrdinalIgnoreCase)) result.Loot = new ContainerLoot();
            result.Loot?.ReadDefaults(source, cls);
            if (cls.Name=="HDiffindo") result.Diffindo=new DiffindoSettings();
            result.Diffindo?.Defaults(source,cls);
            if (cls.Name == "GenericSpawner") result.Spawner = new GenericSpawnerData();
            result.Spawner?.ReadDefaults(source, cls);
            if (cls.Name.Equals("CreatureGenerator", StringComparison.OrdinalIgnoreCase))
            {
                result.CreatureGenerator = new CreatureGeneratorData();
                result.CreatureGenerator.ReadDefaults(source, cls);
            }
            if (cls.Name.Equals("WizardCardIcon", StringComparison.OrdinalIgnoreCase)) result.WizardCard = true;
            if (result.CharacterSells.HasValue || cls.Name.Equals("Characters", StringComparison.OrdinalIgnoreCase))
            {
                byte sells = result.CharacterSells ?? 7;
                TaggedDefaults.TryByte(source, cls, "CharacterSells", ref sells);
                result.CharacterSells = sells;
                byte dialog = result.VendorDialogSet ?? 0;
                TaggedDefaults.TryByte(source, cls, "VendorDialogSet", ref dialog);
                result.VendorDialogSet = dialog;
                if (TaggedDefaults.TryBool(source, cls, "bLuringEnabled", out bool luring)) result.VendorLuring = luring;
                if (TaggedDefaults.TryInt(source, cls, "nLureDistance", out int lureDistance)) result.VendorLureDistance = lureDistance;
                if (TaggedDefaults.TryInt(source, cls, "DuelRank", out int rank)) result.VendorDuelRank = rank;
                foreach (string key in VendorNumberNames)
                    if (TaggedDefaults.TryInt(source, cls, key, out int value)) result.SetVendorNumber(key, value);
            }
            if (result.WizardCard)
            {
                if (TaggedDefaults.TryBool(source, cls, "bVendorsCanSell", out bool vendorStock)) result.CardVendorStock = vendorStock;
                if (TaggedDefaults.TryString(source, cls, "strVendorOwnedAfterGState", out var vendorState))
                    result.CardVendorState = vendorState;
            }
            if (cls.Name.Equals("TriggerSetBaseCharOnPatrolPath", StringComparison.OrdinalIgnoreCase) &&
                TaggedDefaults.TryBool(source,cls,"bAlsoTriggerBaseChar",out var alsoTrigger))
                result.AlsoTriggerPatrolActor=alsoTrigger;
            if (TaggedDefaults.TryBool(source, cls, "bPickupOnTouch", out bool touch)) result.PickupOnTouch = touch;
            if (cls.Name.Equals("Bowtruckle", StringComparison.OrdinalIgnoreCase))
            {
                if (TaggedDefaults.TryFloat(source, cls, "SightRadius", out float bowSight)) result.SpiderSightRadius = bowSight;
                if (TaggedDefaults.TryFloat(source, cls, "startAttack", out float bowAttack)) result.BowtruckleAttackRange = bowAttack * .0254f;
                if (TaggedDefaults.TryFloat(source, cls, "startExcited", out float bowTaunt)) result.BowtruckleTauntRange = bowTaunt * .0254f;
                if (TaggedDefaults.TryFloat(source, cls, "travelFromHome", out float bowWander)) result.BowtruckleWander = bowWander * .0254f;
                if (TaggedDefaults.TryFloat(source, cls, "TauntProbability", out float bowChance)) result.BowtruckleTauntChance = bowChance;
                if (TaggedDefaults.TryFloat(source, cls, "ThrowTime", out float bowFlight)) result.BowtruckleThrowTime = bowFlight;
                if (TaggedDefaults.TryFloat(source, cls, "ThrowDelay", out float bowDelay)) result.BowtruckleThrowDelay = bowDelay;
                if (TaggedDefaults.TryFloat(source, cls, "TwigScale", out float bowTwig)) result.BowtruckleTwigScale = bowTwig;
                if (TaggedDefaults.TryStruct(source, cls, "Damage", "DamageParams", 0, out var bowDamage) && bowDamage.Length == 8)
                {
                    result.BowtruckleContactDamage = BitConverter.ToInt32(bowDamage, 0);
                    result.BowtruckleTwigDamage = BitConverter.ToInt32(bowDamage, 4);
                }
            }
            if (TaggedDefaults.TryStruct(source, cls, "BarkDist", "BarkDistParams", 0, out var barkDist) && barkDist.Length == 8)
            {
                result.BowtruckleBarkMin = BitConverter.ToSingle(barkDist, 0) * .0254f;
                result.BowtruckleBarkMax = BitConverter.ToSingle(barkDist, 4) * .0254f;
            }
            if (cls.Name.Equals("Pig", StringComparison.OrdinalIgnoreCase))
            {
                if (TaggedDefaults.TryFloat(source, cls, "SightRadius", out float pigSight)) result.PigSightRadius = pigSight;
                if (TaggedDefaults.TryBool(source, cls, "bLessFrequentSquealing", out bool rareSqueal))
                    result.PigLessFrequentSquealing = rareSqueal;
            }
            if (cls.Name.Equals("SleepingGoyle", StringComparison.OrdinalIgnoreCase) &&
                TaggedDefaults.TryInt(source, cls, "WakeUpDistance", out int wakeDistance))
                result.GoyleWakeDistance = wakeDistance;
            if (TaggedDefaults.TryBool(source, cls, "bSaveOnce", out bool once)) result.SaveOnce = once;
            if (TaggedDefaults.TryBool(source, cls, "waitForTrigger", out bool spiderWait)) result.SpiderWait = spiderWait;
            if (cls.Name == "SpiderLarge" && TaggedDefaults.TryBool(source, cls, "bDoEvent", out bool terminalEvent))
                result.SpiderDoTerminalEvent = terminalEvent;
            if (cls.Name == "Spider" || cls.Name == "SpiderLarge")
            {
                TaggedDefaults.TryByte(source, cls, "ePreAttackAnim", ref result.SpiderPreAttack);
                if (TaggedDefaults.TryFloat(source, cls, "jumpingDistanceFromHarry", out float preAttackDistance))
                    result.SpiderPreAttackDistance = preAttackDistance * .0254f;
                if (TaggedDefaults.TryFloat(source, cls, "jumpDistance", out float wallJumpDistance))
                    result.SpiderWallJumpDistance = wallJumpDistance * .0254f;
            }
            if (cls.Name == "Spider" || cls.Name == "SpiderSmall" || cls.Name == "SpiderLarge")
            {
                if (TaggedDefaults.TryBool(source, cls, "canWander", out bool wanders)) result.SpiderWanders = wanders;
                if (TaggedDefaults.TryFloat(source, cls, "leaveDeadSpider", out float corpseSeconds)) result.SpiderCorpseSeconds = corpseSeconds;
                if (TaggedDefaults.TryFloat(source, cls, "NormalSpeed", out float normalSpeed)) result.SpiderNormalSpeed = normalSpeed;
                if (TaggedDefaults.TryFloat(source, cls, "attackSpeed", out float attackSpeed)) result.SpiderAttackSpeed = attackSpeed;
                if (TaggedDefaults.TryFloat(source, cls, "SightRadius", out float sight)) result.SpiderSightRadius = sight;
            }
            if (cls.Name == "SpiderSpawner")
            {
                if (TaggedDefaults.TryBool(source, cls, "bSmallSpiders", out bool small)) result.SmallSpiders = small;
                if (TaggedDefaults.TryInt(source, cls, "numSpiders", out int count)) result.SpawnerSpiderCount = count;
                for (int i = 0; i < 5; i++)
                {
                    if (!TaggedDefaults.TryStruct(source, cls, "theSpiders", "SpiderSpawnerParams", i, out var variant)) continue;
                    result.SpiderVariants ??= new byte[5][];
                    result.SpiderVariants[i] = variant;
                }
            }
            if (cls.Name == "SpiderMarker" && TaggedDefaults.TryBool(source, cls, "bCenter", out bool spiderCenter))
                result.SpiderCenter = spiderCenter;
            if (TaggedDefaults.TryFloat(source, cls, "forwardDistance", out float forwardDistance))
                result.SpiderForwardDistance = forwardDistance * .0254f;
            if (TaggedDefaults.TryBool(source, cls, "bKillZone", out bool kill)) result.KillZone = kill;
            if (TaggedDefaults.TryBool(source, cls, "bPainZone", out bool pain)) result.PainZone = pain;
            if (TaggedDefaults.TryInt(source, cls, "DamagePerSec", out int damage)) result.ZoneDamage = damage;
            if (TaggedDefaults.TryName(source, cls, "DamageType", out string damageType)) result.ZoneDamageType = damageType;
            if (TaggedDefaults.TryFloat(source, cls, "fWaitTime", out float wait)) result.BookWait = wait;
            if (TaggedDefaults.TryFloat(source, cls, "fBobAmount", out float bob)) result.BookBob = bob;
            if (cls.Name == "Horklumps")
            {
                if (TaggedDefaults.TryFloat(source, cls, "cloudDamage", out float cloudDamage)) result.CloudDamage = cloudDamage;
                if (TaggedDefaults.TryFloat(source, cls, "cloudLifetime", out float cloudLife)) result.CloudLifetime = cloudLife;
                if (TaggedDefaults.TryFloat(source, cls, "cloudRadius", out float cloudRadius)) result.CloudRadius = cloudRadius * .0254f;
                if (TaggedDefaults.TryFloat(source, cls, "cloudDamageInterval", out float cloudInterval)) result.CloudDamageInterval = cloudInterval;
                if (TaggedDefaults.TryFloat(source, cls, "triggerCloudDistance", out float cloudRange))
                    result.CloudTriggerDistance = cloudRange * .0254f;
            }
            if (cls.Name == "SpikyPlant")
            {
                if (TaggedDefaults.TryFloat(source, cls, "SightRadius", out float spikeSight)) result.SpiderSightRadius = spikeSight;
                TaggedDefaults.TryInt(source, cls, "SpikeDamage", out result.SpikeDamage);
                TaggedDefaults.TryInt(source, cls, "SpikeLift", out result.SpikeLift);
                TaggedDefaults.TryInt(source, cls, "SpikeSpeed", out result.SpikeSpeed);
                TaggedDefaults.TryInt(source, cls, "NumberOfSpikes", out result.NumberOfSpikes);
                TaggedDefaults.TryFloat(source, cls, "durationNoSpikes", out result.DurationNoSpikes);
            }
            if (cls.Name == "HarryToGoyleTrigger")
            {
                if (TaggedDefaults.TryBool(source, cls, "bChangeToHarry", out bool revert)) result.ChangeToHarry = revert;
                if (TaggedDefaults.TryFloat(source, cls, "ParticlesWaitingTime", out float delay))
                    result.TransformationWait = delay;
                if (TaggedDefaults.TryObject(source, cls, "Particles", out int effect, includeClass: true))
                    result.TransformationParticles = source.ObjectName(effect);
            }
            if (cls.Name == "baseBoss" || cls.Name == "BossRailMove")
            {
                if (TaggedDefaults.TryInt(source,cls,"iNumHitsToBeat",out int hitsToWin)) result.BossHits = hitsToWin;
                if (TaggedDefaults.TryFloat(source,cls,"GroundSpeedEnd",out float endSpeed)) result.EndSpeed = endSpeed;
                if (TaggedDefaults.TryName(source,cls,"TriggerToSendOnFirstThrow",out var firstThrow)) result.FirstThrowEvent = firstThrow;
            }
            if (cls.Name == "Ectoplasma" || cls.Name == "EctoplasmaBIG" || cls.Name == "Ectoblob")
            {
                if (TaggedDefaults.TryName(source, cls, "AnimSequence", out string sequence)) result.AnimSequence = sequence;
                if (TaggedDefaults.TryFloat(source, cls, "fShrinkTime", out float shrink)) result.EctoShrink = shrink;
                if (TaggedDefaults.TryFloat(source, cls, "fGrowTime", out float grow)) result.EctoGrow = grow;
                if (TaggedDefaults.TryFloat(source, cls, "fDamageTimer", out float interval)) result.EctoInterval = interval;
                if (TaggedDefaults.TryInt(source, cls, "iDamage", out int hurt)) result.EctoDamage = hurt;
                if (TaggedDefaults.TryBool(source, cls, "bGrowOnEvent", out bool regrow)) result.EctoGrowsOnTrigger = regrow;
                if (TaggedDefaults.TryFloat(source, cls, "DrawScale", out float scale)) result.EctoDefaultScale = scale;
                if (TaggedDefaults.TryFloat(source, cls, "fxParticlesPerSecond", out float rate)) result.EctoFxRate = rate;
                if (TaggedDefaults.TryObject(source, cls, "AmbientSound", out int ambientSound) && ambientSound < 0)
                {
                    var cue = source.Imports[-ambientSound - 1];
                    result.EctoAmbientSound = source.ObjectName(cue.OuterIndex) + "." + cue.Name;
                }
                if (TaggedDefaults.TryObject(source, cls, "fxHitClass", out int hitFx)) result.EctoHitFx = source.ObjectName(hitFx);
                if (TaggedDefaults.TryObject(source, cls, "fxReactClass", out int reactFx)) result.EctoReactFx = source.ObjectName(reactFx);
                if (TaggedDefaults.TryObject(source, cls, "ShrinkSound", out int shrinkSound) && shrinkSound < 0)
                {
                    var shrinkClip = source.Imports[-shrinkSound-1];
                    result.EctoShrinkSound = source.ObjectName(shrinkClip.OuterIndex) + "." + shrinkClip.Name;
                }
            }
            if (result.WizardCard)
            {
                if (TaggedDefaults.TryInt(source, cls, "Id", out int id)) result.WizardCardId = id;
                if (TaggedDefaults.TryBool(source, cls, "bPickupSendsEvent", out bool sends)) result.PickupSendsEvent = sends;
                if (TaggedDefaults.TryName(source, cls, "Event", out string tag)) result.Event = tag;
            }
            if (TaggedDefaults.TryFloat(source, cls, "fTotalFlyTime", out float flyTime)) result.PickupFlyTime = flyTime;
            for (int slot = 0; slot < ActorProperties.ParticleAttachmentSlots; slot++)
            {
                if (TaggedDefaults.TryObject(source, cls, "attachedParticleClass", out int particle, slot, includeClass: true))
                    result.SetParticleAttachment(slot, particle == 0 ? null : source.ObjectName(particle));
                if (TaggedDefaults.TryVector(source, cls, "attachedParticleOffset", out float x, out float y, out float z, slot))
                    result.SetParticleAttachmentOffset(slot, new Vector3(y, z, x) * .0254f);
            }
            if (TaggedDefaults.TryFloat(source, cls, "fMinFlyToHudScale", out float minPickupScale)) result.PickupMinDrawScale = minPickupScale;
            if (TaggedDefaults.TryFloat(source, cls, "fMaxFlyToHudScale", out float maxPickupScale)) result.PickupMaxDrawScale = maxPickupScale;
            TaggedDefaults.TryByte(source, cls, "PickupFlyTo", ref result.PickupFlyTo);
            if (TaggedDefaults.TryInt(source, cls, "nPickupIncrement", out int increment)) result.PickupIncrement = increment;
            if (TaggedDefaults.TryObject(source, cls, "classStatusItem", out int statusItem, includeClass: true))
                result.PickupStatusItem = source.ObjectName(statusItem);
            if (cls.Name == "ChocolateFrog")
            {
                if (TaggedDefaults.TryFloat(source, cls, "fFrogJumpRadius", out float jumpRadius))
                    result.FrogJumpRadius = jumpRadius * .0254f;
                if (TaggedDefaults.TryFloat(source, cls, "fJumpTime", out float jumpSeconds))
                    result.FrogJumpSeconds = jumpSeconds;
            }
            if (cls.Name == "GNOME")
            {
                if (TaggedDefaults.TryFloat(source, cls, "SightRadius", out float gnomeSight)) result.SpiderSightRadius = gnomeSight;
                if (TaggedDefaults.TryFloat(source, cls, "hunger", out float hunger)) result.GnomeHunger = hunger;
                if (TaggedDefaults.TryInt(source, cls, "MaxGoodies", out int limit)) result.GnomeMaxGoodies = limit;
            }
            if (cls.Name == "Tentacula")
            {
                if (TaggedDefaults.TryInt(source, cls, "NumLimbs", out int plantLimbs)) result.TentaculaLimbs = plantLimbs;
                if (TaggedDefaults.TryInt(source, cls, "LimbDamageToHarry", out int limbDamage)) result.TentaculaLimbDamage = limbDamage;
                if (TaggedDefaults.TryInt(source, cls, "BulbDamageToHarry", out int bulbDamage)) result.TentaculaBulbDamage = bulbDamage;
                if (TaggedDefaults.TryBool(source, cls, "bCouldMove", out bool plantMobile)) result.TentaculaMobile = plantMobile;
                if (TaggedDefaults.TryFloat(source, cls, "Scale", out float plantScale)) result.TentaculaScale = plantScale;
                if (TaggedDefaults.TryInt(source, cls, "AttachRaduis", out int plantRange))
                    result.TentaculaAttachDistance = plantRange * .0254f;
                if (TaggedDefaults.TryInt(source, cls, "TooClose", out int plantStop))
                    result.TentaculaStopDistance = plantStop * .0254f;
                if (TaggedDefaults.TryStruct(source, cls, "LimbTimeIdle", "LimitsParams", 0, out var idleRange) &&
                    idleRange.Length == 8)
                    result.TentaculaLimbIdle = new Vector2(BitConverter.ToSingle(idleRange, 4), BitConverter.ToSingle(idleRange, 0));
                if (TaggedDefaults.TryStruct(source, cls, "LimbTimeStunned", "LimitsParams", 0, out var stunRange) &&
                    stunRange.Length == 8)
                    result.TentaculaLimbStun = new Vector2(BitConverter.ToSingle(stunRange, 4), BitConverter.ToSingle(stunRange, 0));
            }
            if (TaggedDefaults.TryName(source, cls, "EventToSendOnPickup", out string pickupEvent)) result.EventToSendOnPickup = pickupEvent;
            if (TaggedDefaults.TryObject(source, cls, "soundPickup2", out int otherSound))
                result.PickupSound2 = otherSound == 0 ? null : source.ObjectName(otherSound);
            if (TaggedDefaults.TryObject(source, cls, "soundPickup", out int sound))
                result.PickupSound = sound == 0 ? null : source.ObjectName(sound);
            if (TaggedDefaults.TryFloat(source, cls, "GroundSpeed", out float groundSpeed)) result.GroundSpeed = groundSpeed;
            if (TaggedDefaults.TryFloat(source, cls, "SplineSpeed", out float splineSpeed)) result.PawnSplineSpeed = splineSpeed;
            if (cls.Name.Equals("InterpolationPoint", StringComparison.OrdinalIgnoreCase) &&
                TaggedDefaults.TryFloat(source, cls, "DesiredSpeed", out float desiredSpeed))
                result.SplinePointSpeed = desiredSpeed;
            if (TaggedDefaults.TryName(source, cls, "RunAnimName", out string runAnimation)) result.RunAnimName = runAnimation;
            if (cls.Name == "CornishPixie")
            {
                if (TaggedDefaults.TryInt(source, cls, "numAttacksDefault", out int pixieHits)) result.PixieHits = pixieHits;
                if (TaggedDefaults.TryFloat(source, cls, "timeStunned", out float pixieStun)) result.PixieStunSeconds = pixieStun;
                if (TaggedDefaults.TryFloat(source, cls, "SightRadius", out float pixieSight)) result.SpiderSightRadius = pixieSight;
                if (TaggedDefaults.TryFloat(source, cls, "fDamageAmount", out float pixieDamage)) result.ImpDamage = pixieDamage;
                if (TaggedDefaults.TryFloat(source, cls, "StayOnSplineDefault", out float splineDuration)) result.PixieStayOnSpline = splineDuration;
                if (TaggedDefaults.TryFloat(source, cls, "StopAttackDistance", out float stop)) result.PixieStopAttackDistance = stop;
                if (TaggedDefaults.TryFloat(source, cls, "encroachRadius", out float encroach)) result.PixieEncroachRadius = encroach;
                if (TaggedDefaults.TryBool(source, cls, "goToPatrolPoint", out bool approach)) result.PixieGoToPatrolPoint = approach;
                if (TaggedDefaults.TryName(source, cls, "patrolPointTag", out string patrolTag)) result.PixiePatrolPointTag = patrolTag;
                if (TaggedDefaults.TryObject(source, cls, "fxFlyParticleEffectClass", out int fly, includeClass: true))
                    result.PixieFlightEffect = source.ObjectName(fly);
            }
            if (TaggedDefaults.TryFloat(source, cls, "fPatrolAnimRate", out float patrolRate)) result.PatrolAnimRate = patrolRate;
            if (TaggedDefaults.TryFloat(source, cls, "FinalGroundSpeed", out float finalGroundSpeed)) result.FinalGroundSpeed = finalGroundSpeed;
            if (TaggedDefaults.TryFloat(source, cls, "fRaiseAmount", out float rise)) result.PadRaise = rise * .0254f;
            if (TaggedDefaults.TryFloat(source, cls, "fTimeToHitTarget", out float flight)) result.PadTime = flight;
            if (TaggedDefaults.TryFloat(source, cls, "PadSpeed", out float padSpeed)) result.PadSpeed = padSpeed * .0254f;
            // SpongifyPad.stateEnabled compares elapsed time with Default.fTimeEnabled.
            if (TaggedDefaults.TryFloat(source, cls, "fTimeEnabled", out float duration)) result.PadEnabledTime = duration;
            if (TaggedDefaults.TryRotatorYaw(source, cls, "RotationRate", out int yawRate)) result.YawRate = yawRate * (360f / 65536f);
            if (TaggedDefaults.TryVector(source, cls, "PadDir", out var px, out var py, out var pz)) result.PadDirection = new Vector3(py,pz,px);
            if (TaggedDefaults.TryVector(source, cls, "ZoneGravity", out var gx, out var gy, out var gz)) result.ZoneGravity = new Vector3(gy,gz,gx) * .0254f;
            if (TaggedDefaults.TryBool(source, cls, "bEnableOnEvent", out bool gated)) result.PadWaitForEvent = gated;
            if (TaggedDefaults.TryFloat(source, cls, "fGroundspeedNormal", out float snailSpeed)) result.SnailPatrolSpeed = snailSpeed;
            if (cls.Name.Equals("orangesnail", StringComparison.OrdinalIgnoreCase))
            {
                if (TaggedDefaults.TryBool(source, cls, "bAllowRam", out bool ramAllowed)) result.SnailAllowsRam = ramAllowed;
                if (TaggedDefaults.TryFloat(source, cls, "fGroundspeedRam", out float ramSpeed)) result.SnailRamSpeed = ramSpeed;
                if (TaggedDefaults.TryFloat(source, cls, "fGroundspeedEcto", out float ectoPatrol)) result.SnailEctoPatrolSpeed = ectoPatrol;
                if (TaggedDefaults.TryFloat(source, cls, "fGroundspeedEctoRam", out float ectoRam)) result.SnailEctoRamSpeed = ectoRam;
                if (TaggedDefaults.TryFloat(source, cls, "fTrailDamageWait", out float rearm)) result.SnailDamageWait = rearm;
                if (TaggedDefaults.TryInt(source, cls, "nNormalBodyDamage", out int bodyDamage)) result.SnailBodyDamage = bodyDamage;
                if (TaggedDefaults.TryInt(source, cls, "nRamBodyDamage", out int ramDamage)) result.SnailRamDamage = ramDamage;
                if (TaggedDefaults.TryInt(source, cls, "nBumpRetreatMin", out int retreatMin)) result.SnailRetreatMin = retreatMin;
                if (TaggedDefaults.TryInt(source, cls, "nBumpRetreatMax", out int retreatMax)) result.SnailRetreatMax = retreatMax;
            }
            if (TaggedDefaults.TryName(source, cls, "WalkAnimName", out var walk)) result.WalkAnimName = walk;
            if (TaggedDefaults.TryBool(source, cls, "bFallDistanceCheck", out bool fallCheck)) result.FallDistanceCheck = fallCheck;
            if (TaggedDefaults.TryInt(source, cls, "iNumSpellHitsToFlipDefault", out int hits)) result.HitsToFlip = hits;
            if (TaggedDefaults.TryFloat(source, cls, "fStunDuration", out float stun)) result.StunDuration = stun;
            if (TaggedDefaults.TryFloat(source, cls, "fTimeSpentOnBack", out float back)) result.TimeOnBack = back;
            if (TaggedDefaults.TryFloat(source, cls, "fFlipPushForceXY", out float push)) result.FlipPushXY = push;
            if (TaggedDefaults.TryFloat(source, cls, "fFlipPushForceZ", out float up)) result.FlipPushZ = up;
            if (TaggedDefaults.TryBool(source, cls, "bFlipPushable", out bool pushable)) result.FlipPushable = pushable;
            TaggedDefaults.TryByte(source, cls, "eVulnerableToSpell", ref result.VulnerableToSpell);
            if (TaggedDefaults.TryBool(source, cls, "bProjTarget", out bool target)) result.ProjTarget = target;
            if (TaggedDefaults.TryBool(source, cls, "bGestureFaceHorizOnly", out bool horizontal)) result.HorizontalGesture = horizontal;
            if (TaggedDefaults.TryFloat(source, cls, "GestureDistance", out float distance)) result.GestureDistance = distance * .0254f;
            if (TaggedDefaults.TryFloat(source, cls, "SizeModifier", out float modifier)) result.GestureSize = modifier;
            if (TaggedDefaults.TryStruct(source, cls, "CentreOffset", "Vector", 0, out var center)) result.GestureCenter = ContainerLoot.Vector(center);
            if (TaggedDefaults.TryFloat(source, cls, "CollisionWidth", out float width)) result.CollisionWidth = width * .0254f;
            TaggedDefaults.TryByte(source, cls, "CollideType", ref result.CollideType);
            if (cls.Name.Equals("CauldronMixing", StringComparison.OrdinalIgnoreCase))
            {
                if (TaggedDefaults.TryBool(source, cls, "bMixingEnabled", out bool mixing)) result.MixingEnabled = mixing;
                TaggedDefaults.TryByte(source, cls, "StartMixOn", ref result.StartMixOn);
            }
            if (TaggedDefaults.TryBool(source, cls, "bBlockCamera", out bool camera)) result.BlocksCamera = camera;
            if (TaggedDefaults.TryBool(source, cls, "bTriggerToggles", out bool toggle)) result.TriggerTogglesCollision = toggle;
            if (TaggedDefaults.TryBool(source, cls, "bBlockPlayers", out bool block)) result.BlocksPlayers = block;
            if (TaggedDefaults.TryBool(source, cls, "bBlockActors", out bool blocksActors)) result.BlocksActors = blocksActors;
            if (TaggedDefaults.TryBool(source, cls, "bCollideActors", out bool collide)) result.CollideActors = collide;
            if (TaggedDefaults.TryFloat(source, cls, "CollisionRadius", out float cylinder)) result.CollisionRadius = cylinder * .0254f;
            if (TaggedDefaults.TryFloat(source, cls, "CollisionHeight", out float height)) result.CollisionHeight = height * .0254f;
            TaggedDefaults.TryByte(source, cls, "LightBrightness", ref result.Brightness);
            TaggedDefaults.TryByte(source, cls, "LightHue", ref result.Hue);
            TaggedDefaults.TryByte(source, cls, "LightSaturation", ref result.Saturation);
            TaggedDefaults.TryByte(source, cls, "LightSource", ref result.LightSource);
            TaggedDefaults.TryByte(source, cls, "LightType", ref result.LightType);
            TaggedDefaults.TryByte(source, cls, "LightEffect", ref result.LightEffect);
            TaggedDefaults.TryByte(source, cls, "LightPeriod", ref result.LightPeriod);
            TaggedDefaults.TryByte(source, cls, "LightPhase", ref result.LightPhase);
            TaggedDefaults.TryByte(source, cls, "LightCone", ref result.LightCone);
            TaggedDefaults.TryByte(source, cls, "AmbientBrightness", ref result.AmbientBrightness);
            TaggedDefaults.TryByte(source, cls, "AmbientHue", ref result.AmbientHue);
            TaggedDefaults.TryByte(source, cls, "AmbientSaturation", ref result.AmbientSaturation);
            TaggedDefaults.TryByte(source, cls, "AmbientGlow", ref result.AmbientGlow);
            TaggedDefaults.TryByte(source, cls, "SpecularWidth", ref result.SpecularWidth);
            if (TaggedDefaults.TryInt(source, cls, "DesiredMaxLightCount", out int lightCount)) result.DesiredMaxLightCount = lightCount;
            if (TaggedDefaults.TryInt(source, cls, "LightThreshold", out int lightThreshold)) result.LightThreshold = lightThreshold;
            if (TaggedDefaults.TryBool(source, cls, "bStatic", out bool fixedInWorld)) result.Static = fixedInWorld;
            if (TaggedDefaults.TryFloat(source, cls, "DrawScale", out float lightScale)) result.MeshLightScale = lightScale;
            if (TaggedDefaults.TryFloat(source, cls, "LightRadius", out float radius)) result.Radius = radius;
            if (TaggedDefaults.TryFloat(source, cls, "LightRadiusInner", out float inner)) result.LightRadiusInner = inner;
            if (TaggedDefaults.TryFloat(source, cls, "Brightness", out float level)) result.LevelBrightness = level;
            if (TaggedDefaults.TryFloat(source, cls, "ScaleGlow", out float glow)) result.ScaleGlow = glow;
            if (TaggedDefaults.TryFloat(source, cls, "SpecularGlow", out float specular)) result.SpecularGlow = specular;
            if (TaggedDefaults.TryBool(source, cls, "bDarkLight", out bool dark)) result.DarkLight = dark;
            if (TaggedDefaults.TryBool(source, cls, "bSpecialLit", out bool special)) result.SpecialLit = special;
            if (TaggedDefaults.TryBool(source, cls, "bUnlit", out bool unlit)) result.Unlit = unlit;
            if (TaggedDefaults.TryBool(source, cls, "bInitiallyOn", out bool on)) result.InitiallyOn = on;
            return result;
        }
    }
}
