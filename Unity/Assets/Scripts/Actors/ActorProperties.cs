using System.IO;
using Hp2.Packages;
using UnityEngine;

namespace Hp2.Actors
{
    public sealed class LessonSettings
    {
        public byte Shape;
        public string Board, Camera, Path, Start, End;
        public float WandSpeed;
        public int FirstRound;
        public readonly int[] Loops = new int[3];
    }

    public sealed class ActorProperties
    {
        internal static float StepYaw(float from, float to, float rate, float delta)
        {
            const float degreesPerUnit = 360f / 65536f;
            float step = Mathf.Round(Mathf.Abs(rate / degreesPerUnit) * delta) * degreesPerUnit;
            float distance = Mathf.Repeat(to, 360f) - Mathf.Repeat(from, 360f);
            // Unreal's fixedTurn wraps at a difference of exactly half a turn.
            if (Mathf.Abs(distance) >= 180f) distance -= Mathf.Sign(distance) * 360f;
            if (Mathf.Abs(distance) <= step) return to;
            return from + Mathf.Sign(distance) * step;
        }

        public LessonSettings Lesson;
        public string AnimSequence, FirstPatrolPoint, PatrolDestination, SplinePathName, FirstSplinePoint;
        internal float? AnimFrame, AnimRate;
        internal bool? AnimLoop;
        public bool AlsoTriggerPatrolActor;
        public float PatrolPause, SnailPatrolSpeed;
        internal bool SnailAllowsRam;
        internal int SnailBodyDamage = 5, SnailRamDamage = 25, SnailRetreatMin = 100, SnailRetreatMax = 200;
        internal float SnailRamSpeed = 100f, SnailDamageWait = 2f;
        internal float? SnailEctoPatrolSpeed, SnailEctoRamSpeed;
        public bool FallDistanceCheck;
        internal Vector4?[,] WillowTiming;
        internal int?[] WillowDamage;
        internal float EctoShrink, EctoGrow, EctoInterval, EctoDefaultScale, EctoFxRate;
        internal int EctoDamage;
        internal bool EctoGrowsOnTrigger;
        internal string RailTag, HarryRailTag, BossDefeatedEvent, BossSecondDefeatedEvent, FirstThrowEvent;
        internal int BossHits;
        internal int AnchorIndex, GrateFlyOffYaw;
        internal string DespawnEvent;
        internal float? ImpDamage, ImpStunSeconds, ImpCarryWarning;
        internal float CloudDamage, CloudLifetime, CloudRadius, CloudDamageInterval;
        internal float? CloudTriggerDistance;
        internal bool ImpWait;
        internal bool SpiderWait, SpiderDoTerminalEvent, PixieGoToPatrolPoint;
        internal string PixiePatrolPointTag, PixieFlightEffect;
        internal float PixieStayOnSpline = 3f, PixieStopAttackDistance = 800f, PixieEncroachRadius = 50f;
        internal bool SpiderWanders, SpiderCenter;
        internal float SpiderCorpseSeconds;
        internal byte SpiderPreAttack;
        internal float? SpiderPreAttackDistance, SpiderWallJumpDistance;
        internal int? PixieHits;
        internal float? PixieStunSeconds;
        internal byte[][] AragogWaves, SpiderVariants;
        internal string SpiderGroup;
        internal int SmallSpiderCount, LargeSpiderCount, SpawnerSpiderCount, AragogAnchorRatio, AragogSpiderIncrement;
        internal bool SmallSpiders;
        internal float SpiderCheckTime;
        // HGame.SpiderLarge / HGame.SpiderMarker fields used by Adv8Forest.
        internal float SpiderNormalSpeed, SpiderAttackSpeed, SpiderStunSeconds, SpiderSightRadius;
        internal int SpikeDamage, SpikeLift, SpikeSpeed, NumberOfSpikes;
        internal float DurationNoSpikes;
        internal float SpiderForwardDistance;
        internal int SpiderHitsToFlip;
        internal bool SpiderJumper;
        internal float AragogWebLifetime, AragogAttackInterval, AragogWeakDamage, AragogBiteDamage, AragogBigBiteDamage;
        internal float EndSpeed;
        internal string EctoShrinkSound, EctoHitFx, EctoReactFx, EctoAmbientSound;
        internal ChallengeSettings Challenge;
        public byte[] LessonArrows;
        public string Group, Tag, Event, CutName, FileName, NewMapName, NextLevelName, InitialState, ClassProximityType;
        public string NextPatrolName, BumpLineSet, BumpLinePrefix;
        public string AttachTag, MoverReturnGroup;
        internal int AttachmentBase;
        internal bool MoverSlave;
        public bool? UseBumpLines, RandomBumpLines;
        internal byte? CharacterSells, VendorDialogSet;
        internal bool? VendorLuring, CardVendorStock;
        internal int? VendorDuelRank, VendorLureDistance;
        internal string CardVendorState;
        internal System.Collections.Generic.Dictionary<string, int> VendorNumbers;
        internal bool? BumpCollides, BumpBlocksPlayer, CouldWatchForHarry;
        internal string[] AlarmLines, AlarmAnimations;
        internal string[] WatchLines, WatchAnimations;
        internal float? WatchDistance;
        internal bool PatrolUseLookDir;
        internal string PatrolPauseAnim;
        public bool HasCollisionRadiusOverride;
        public string PreviousLevelName, LevelEnterText;
        public bool LeadWait;
        public bool CollideActors = true, InitiallyActive = true, SinglePlayerStart = true, Enabled = true;
        public int WizardCardId;
        public bool WizardCard, PickupOnTouch, PickupSendsEvent;
        public string PickupSound, PickupSound2, EventToSendOnPickup;
        public float PickupFlyTime;
        internal float PickupMinDrawScale, PickupMaxDrawScale;
        public byte PickupFlyTo;
        internal int PickupIncrement;
        internal string PickupStatusItem;
        internal float FrogJumpRadius, FrogJumpSeconds;
        internal float PigSightRadius;
        internal float GnomeHunger = .94f;
        internal int GnomeMaxGoodies = 15;
        internal bool PigLessFrequentSquealing;
        internal int GoyleWakeDistance;
        internal string[] HedwigPaths;
        internal bool HedwigWaitForScript;
        internal float PawnSplineSpeed, SplinePointSpeed;
        internal string SplinePatrolAnimation;
        public bool LoopPath, UseFraySplines;
        public float? Opacity;
        internal int TentaculaLimbs, TentaculaLimbDamage, TentaculaBulbDamage;
        internal float TentaculaScale = 1f, TentaculaAttachDistance, TentaculaStopDistance;
        internal Vector2 TentaculaLimbIdle, TentaculaLimbStun;
        internal float BowtruckleAttackRange, BowtruckleTauntRange, BowtruckleWander, BowtruckleTauntChance;
        internal float BowtruckleThrowTime, BowtruckleThrowDelay, BowtruckleTwigScale;
        internal float BowtruckleBarkMin, BowtruckleBarkMax;
        internal int BowtruckleContactDamage, BowtruckleTwigDamage;
        internal bool TentaculaMobile;
        public bool OnceOnly, MatchTag, SendEventOnEvent, DoActionWhenTriggered;
        public byte TellOtherTrigger;
        public float ReTriggerDelay, RepeatTriggerTime;
        internal float? TimerDuration;
        internal int SnitchLessonSeconds;
        internal int MockGameSeconds;
        internal string LeagueDied, LeagueTrenchEvent, LeagueFinalWon, LeagueFinalLost, LeagueFinalDied, LeagueFinalEnd;
        internal string MockWonEvent, MockLostEvent, MockEndEvent;
        internal string QuidditchFlightPath;
        internal bool SaveOnce, KillZone, PainZone;
        internal float BookWait, BookBob;
        internal int ZoneDamage;
        internal string ZoneDamageType;
        internal string SnitchCaughtEvent, SnitchEndEvent;
        internal bool? TimerStartsOnLoad;
        internal string ExcludeGameStates;
        internal bool? InCurrentGameState;
        internal bool PresentIn(string state)
        {
            if (!string.IsNullOrEmpty(ExcludeGameStates) && !string.IsNullOrEmpty(state))
                foreach (string excluded in ExcludeGameStates.Split(','))
                    if (string.Equals(excluded.Trim(), state, System.StringComparison.OrdinalIgnoreCase)) return false;
            return Hp2.Cutscenes.CampaignState.InLevelGroup(Group, state);
        }

        public bool BlocksCamera, BlocksPlayers, TriggerTogglesCollision;
        internal bool BlocksActors;
        internal float GestureSize = 1f, GestureDistance;
        internal Vector3 GestureCenter;
        internal bool HorizontalGesture;
        internal byte? CountLimit;
        internal bool? ResetCounter, LoopEvents, ShowCount;
        internal string CountMessage, CompleteMessage, TriggerMessage;
        internal string[] OutEvents;
        internal bool MixingEnabled;
        internal byte StartMixOn;
        internal float[] OutDelays, FlashTiming;
        public byte TriggerType, VulnerableToSpell, CollideType;
        public int HitsToFlip;
        public float StunDuration, TimeOnBack, FlipPushXY, FlipPushZ;
        internal float PadRaise, PadTime, PadSpeed, PadEnabledTime, YawRate;
        internal Vector3 PadDirection, ZoneGravity;
        internal bool PadWaitForEvent;
        public bool FlipPushable, Opened;
        public float CollisionWidth;
        public float MoveIncrement = 64f * .0254f, OmniGridSize = 2f * .0254f, DelayTime;
        public int OpeningSound;
        public bool OmniGridMover;
        public bool ProjTarget, HitJustFromFront, ThrownObjectDamage;
        public bool InfiniteLumos, LumosEnter = true, LumosLeave, LumosUseZ, SpellCausesTrigger;
        public float LumosDistance = 512f * .0254f, LumosZDistance = 64f * .0254f;
        public bool CutTriggerStarts, CutLevelLoadStarts, CutToggleBump, CutBumpStarts = true, CutPlayOnce = true;
        // HGame.CutScene enables bSkipAllowed in its class defaults.
        public bool CutSkipAllowed = true;
        public System.Collections.Generic.SortedDictionary<int, string> EmbeddedThreads;
        // Engine.Triggers overrides the inherited Actor cylinder to 40 by 40 Unreal units.
        public float CollisionRadius = 40f * 0.0254f, CollisionHeight = 40f * 0.0254f;
        internal float? EyeHeight;
        public float? GroundSpeed, GroundWalkSpeed, GroundRunSpeed, DuelIntellect;
        public float? FinalGroundSpeed, PatrolAnimRate;
        public string DuelWonEvent, DuelLostEvent;
        public byte? DuelHouse;
        public string WalkAnimName, RunAnimName, IdleAnimName;
        public float DrawScale = 1f;
        public int? MeshOverride;
        internal UnrealPackage SkinPackage;
        internal System.Collections.Generic.Dictionary<int,int> SkinOverrides;
        public int SoundReference, AmbientSound, SpawnClass;
        internal bool SpawnThrowsItem, SpawnDirectional, SpawnVerticalOnly;
        internal float SpawnVelocityMultiplier = 1f, SpawnExtraHeightVelocity;
        internal string TransformationParticles;
        internal float TransformationWait;
        internal bool ChangeToHarry;
        internal ElevatorData Elevator;
        internal PicturePuzzleData PicturePuzzle;
        internal string PuzzleName;
        internal bool TriggerClass, MoverClass;
        public bool LoopStartsMoving, LoopCanToggle;
        public int Brush, KeyNum, NumKeys = 2;
        public float MoveTime = 1f;
        public float StayOpenTime = 4f;
        public Vector3? SecondKey;
        public Vector3 PrePivot;
        public bool HasPrePivotOverride, HasCollisionHeightOverride, HasCollideTypeOverride;
        public bool? AlignBottom, AlignBottomAlways, CollideWorld, Static;
        public byte? PhysicsMode;
        public float? SavedPrePivotZ;
        public bool HasRotationKeys;
        public float SoundVolume = 128, SoundRadius = 32, SoundPitch = 64, SoundRadiusMultiplier = 32;
        public bool UseSoundParameters = true;
        public byte? RenderStyle;
        public bool Hidden, HasHiddenOverride, HasDrawScaleOverride;
        public bool Flash = true;
        public float ViewFadeTime = .25f;
        public Color ViewFade = new Color(1, 1, 1, 0);
        public string Song;
        public float FadeInTime, FadeOutTime, SongTimestamp;
        public bool FadeOutAllSongs, SongOnceOnly, EventOnMusicLoop;
        public bool? CancelSongOnRetrigger, AllowOnlyOneTrack;
        public int PathIndex;
        public string NextInterpolationPoint;
        public bool HasNextInterpolationPoint;
        public bool EndOfPath, ForceFinalMatch;
        public Vector3 OutgoingControl, IncomingControl;
        public Vector3 Position;
        public Quaternion Rotation = Quaternion.identity;
        public byte Brightness, Hue, Saturation, LightSource, LightType, LightEffect, LightCone, LightPeriod, LightPhase;
        public float Radius, LightRadiusInner, LevelBrightness = 1f, ScaleGlow = 1f, SpecularGlow = 1f;
        public byte AmbientBrightness, AmbientHue, AmbientSaturation, AmbientGlow, SpecularWidth = 170;
        public bool DarkLight, SpecialLit, Unlit, InitiallyOn;
        internal int DesiredMaxLightCount = 32, LightThreshold = 32;
        internal float MeshLightScale = 1f;
        public ContainerLoot Loot;
        internal GenericSpawnerData Spawner;
        internal CreatureGeneratorData CreatureGenerator;
        internal DiffindoSettings Diffindo;
        internal const int ParticleAttachmentSlots = 2;
        internal struct ParticleAttachment
        {
            internal string Effect;
            internal Vector3 Offset;
        }
        internal ParticleAttachment[] ParticleAttachments;

        internal void SetParticleAttachment(int slot, string effect)
        {
            ParticleAttachments ??= new ParticleAttachment[ParticleAttachmentSlots];
            ParticleAttachments[slot].Effect = effect;
        }

        internal void SetParticleAttachmentOffset(int slot, Vector3 offset)
        {
            ParticleAttachments ??= new ParticleAttachment[ParticleAttachmentSlots];
            ParticleAttachments[slot].Offset = offset;
        }

        internal ActorProperties CloneLighting()
        {
            var clone = (ActorProperties)MemberwiseClone();
            clone.Loot = Loot?.Copy();
            clone.Spawner = Spawner?.Copy();
            clone.CreatureGenerator = CreatureGenerator?.Copy();
            clone.Diffindo = Diffindo?.Copy();
            if (SpiderVariants != null) clone.SpiderVariants = (byte[][])SpiderVariants.Clone();
            if (ParticleAttachments != null) clone.ParticleAttachments = (ParticleAttachment[])ParticleAttachments.Clone();
            if (VendorNumbers != null)
                clone.VendorNumbers = new System.Collections.Generic.Dictionary<string, int>(VendorNumbers,
                    System.StringComparer.OrdinalIgnoreCase);
            return clone;
        }

        internal void SetVendorNumber(string name, int value)
        {
            VendorNumbers ??= new System.Collections.Generic.Dictionary<string, int>(System.StringComparer.OrdinalIgnoreCase);
            VendorNumbers[name] = value;
        }

        internal ActorProperties WithMapLighting(UnrealPackage map, PackageExport actor)
        {
            var instance = CloneLighting();
            instance.Tag = map.ClassName(actor);
            ReadInto(map, actor, instance);
            return instance;
        }

        public static ActorProperties Read(UnrealPackage package, PackageExport actor)
        {
            var actorClass = package.ClassName(actor);
            var result = new ActorProperties { Tag = actorClass, ProjTarget = actorClass == "spellTrigger" };
            if (actorClass == "ChallengeScoreManager") result.Challenge = new ChallengeSettings();
            if (actorClass == "SpellLessonTrigger") result.Lesson = new LessonSettings();
            if (actorClass == "SpellLessonInterpolationPoint") result.LessonArrows = new byte[] { 4, 4, 4 };
            if (actorClass == "GridMover") result.StayOpenTime = 0;
            if (actorClass.Equals("CreatureGenerator", System.StringComparison.OrdinalIgnoreCase))
                result.CreatureGenerator = new CreatureGeneratorData();
            if (actorClass == "CutScene")
                result.CollisionRadius = result.CollisionHeight = 22f * .0254f;
            ReadInto(package, actor, result);
            return result;
        }

        private static void ReadInto(UnrealPackage package, PackageExport actor, ActorProperties properties)
        {
            string typeName = package.ClassName(actor);
            bool spawnTrigger = string.Equals(typeName, "SpawnThingy", System.StringComparison.OrdinalIgnoreCase);
            if (typeName == "PuzzleTrigger") properties.PicturePuzzle = new PicturePuzzleData();
            if (typeName == "LoopMover" || typeName == "Mover" || typeName == "ElevatorMover" || typeName == "ElevatorTrigger" ||
                typeName == "GridMover") properties.Elevator = new ElevatorData();
            using (var reader = new BinaryReader(new MemoryStream(package.ReadPayload(actor))))
            {
                if ((actor.Flags & 0x02000000) != 0)
                {
                    int node = UnrealPackage.Compact(reader);
                    UnrealPackage.Compact(reader);
                    reader.ReadUInt64();
                    reader.ReadInt32();
                    if (node != 0) UnrealPackage.Compact(reader);
                }
                while (true)
                {
                    string name = package.Names[UnrealPackage.Compact(reader)];
                    if (name == "None") return;
                    int info = reader.ReadByte();
                    int type = info & 15;
                    if (type == 10) UnrealPackage.Compact(reader);
                    int size = ReadSize(reader, (info >> 4) & 7);
                    if (type == 3)
                    {
                        bool value = (info & 128) != 0;
                        if (name == "bIsOpen" && properties.PicturePuzzle != null) properties.PicturePuzzle.Open = value;
                        properties.Elevator?.ReadFlag(name, value);
                        switch (name)
                        {
                            case "bAnimLoop": properties.AnimLoop = value; break;
                            case "bWaitForTrigger": properties.ImpWait = value; break;
                            case "waitForTrigger": properties.SpiderWait = value; break;
                            case "bDoEvent": properties.SpiderDoTerminalEvent = value; break;
                            case "goToPatrolPoint": properties.PixieGoToPatrolPoint = value; break;
                            case "canWander": properties.SpiderWanders = value; break;
                            case "bCenter": properties.SpiderCenter = value; break;
                            case "bSmallSpiders": properties.SmallSpiders = value; break;
                            case "bJumper": properties.SpiderJumper = value; break;
                            case "bAllowRam": properties.SnailAllowsRam = value; break;
                            case "bMakeLumosInfinite": properties.InfiniteLumos = value; break;
                            case "bSpellCausesTrigger": properties.SpellCausesTrigger = value; break;
                            case "bChangeToHarry": properties.ChangeToHarry = value; break;
                            case "bSaveOnce": properties.SaveOnce = value; break;
                            case "bKillZone": properties.KillZone = value; break;
                            case "bPainZone": properties.PainZone = value; break;
                            case "bPickupSendsEvent": properties.PickupSendsEvent = value; break;
                            case "bThrowItem": if (spawnTrigger) properties.SpawnThrowsItem = value; break;
                            case "bDirectional": if (spawnTrigger) properties.SpawnDirectional = value; break;
                            case "bKeepingTryingSpawnZOnly": if (spawnTrigger) properties.SpawnVerticalOnly = value; break;
                            case "bPickupOnTouch": properties.PickupOnTouch = value; break;
                            case "bInCurrentGameState": properties.InCurrentGameState = value; break;
                            case "bLessFrequentSquealing": properties.PigLessFrequentSquealing = value; break;
                            case "bDoNothingAtStartup": properties.HedwigWaitForScript = value; break;
                            case "bLoopPath": properties.LoopPath = value; break;
                            case "bUseFraySplines": properties.UseFraySplines = value; break;
                            case "bLuringEnabled": properties.VendorLuring = value; break;
                            case "bVendorsCanSell": properties.CardVendorStock = value; break;
                            case "bCouldMove": properties.TentaculaMobile = value; break;
                            case "bEventEntering": properties.LumosEnter = value; break;
                            case "bEventLeaving": properties.LumosLeave = value; break;
                            case "bUseBumpLine": properties.UseBumpLines = value; break;
                            case "bDoRandomBumpLine": properties.RandomBumpLines = value; break;
                            case "bCouldWatchForHarry": properties.CouldWatchForHarry = value; break;
                            case "bUseLookDir": properties.PatrolUseLookDir = value; break;
                            case "bUseZDistanceCheck": properties.LumosUseZ = value; break;
                            case "bStatic": properties.Static = value; break;
                            case "bSlave": properties.MoverSlave = value; break;
                            case "bAlignBottom": properties.AlignBottom = value; break;
                            case "bAlignBottomAlways": properties.AlignBottomAlways = value; break;
                            case "bCollideWorld": properties.CollideWorld = value; break;
                            case "bFallDistanceCheck": properties.FallDistanceCheck = value; break;
                            case "bDarkLight": properties.DarkLight = value; break;
                            case "bSpecialLit": properties.SpecialLit = value; break;
                            case "bUnlit": properties.Unlit = value; break;
                            case "bInitiallyOn": properties.InitiallyOn = value; break;
                            case "bBumpStarts": properties.CutBumpStarts = value; break;
                            case "bTriggerTogglesBumpStart": properties.CutToggleBump = value; break;
                            case "bTriggerStarts": properties.CutTriggerStarts = value; break;
                            case "bLevelLoadStarts": properties.CutLevelLoadStarts = value; break;
                            case "bPlayOnce": properties.CutPlayOnce = value; break;
                            case "bSkipAllowed": properties.CutSkipAllowed = value; break;
                            case "bRandomBean": case "bRandomBeans":
                                if (properties.Loot != null) properties.Loot.Randomize = value;
                                break;
                            case "bFlipPushable": properties.FlipPushable = value; break;
                            case "bOpened": properties.Opened = value; break;
                            case "bProjTarget": properties.ProjTarget = value; break;
                            case "bThrownObjectDamage": properties.ThrownObjectDamage = value; break;
                            case "bHitJustFromFront": properties.HitJustFromFront = value; break;
                            case "bResetWhenDone": properties.ResetCounter = value; break;
                            case "bShowMessage": properties.ShowCount = value; break;
                            case "bLoop": properties.LoopEvents = value; break;
                            case "bUseDiffindoSpellHitFX": if (properties.Diffindo!=null) properties.Diffindo.impactFx=value; break;
                            case "bGestureFaceHorizOnly": properties.HorizontalGesture = value; break;
                            case "bStartOnLevelLoad": properties.TimerStartsOnLoad = value; break;
                            case "bBlockCamera": properties.BlocksCamera = value; break;
                            case "bMixingEnabled": properties.MixingEnabled = value; break;
                            case "bTriggerToggles": properties.TriggerTogglesCollision = value; break;
                            case "bBlockActors": properties.BlocksActors = value; break;
                            case "bBlockPlayers": properties.BlocksPlayers = value; properties.BumpBlocksPlayer = value; break;
                            case "bCollideActors": properties.CollideActors = value; properties.BumpCollides = value; break;
                            case "bInitiallyActive": properties.InitiallyActive = value; break;
                            case "bSinglePlayerStart": properties.SinglePlayerStart = value; break;
                            case "FadeOutAllSongs": properties.FadeOutAllSongs = value; break;
                            case "bOnceOnly": properties.SongOnceOnly = value; break;
                            case "bCancelOnRetrigger": properties.CancelSongOnRetrigger = value; break;
                            case "bAllowOnlyOneTrack": properties.AllowOnlyOneTrack = value; break;
                            case "bEventOnMusicLoop": properties.EventOnMusicLoop = value; break;
                            case "bForceFinalMatch": properties.ForceFinalMatch = value; break;
                            case "bEndOfPath": properties.EndOfPath = value; break;
                            case "bStartLevelMoving": properties.LoopStartsMoving = value; break;
                            case "bAlsoTriggerBaseChar": properties.AlsoTriggerPatrolActor = value; break;
                            case "bAllowTriggerToggle": properties.LoopCanToggle = value; break;
                            case "bGrowOnEvent": properties.EctoGrowsOnTrigger = value; break;
                            case "bHidden": properties.HasHiddenOverride = true; properties.Hidden = value; break;
                            case "bFlash": properties.Flash = value; break;
                            case "bDestroable": if (properties.Spawner != null) properties.Spawner.DestroyOnEnd = value; break;
                            case "bLeadActorWaitPoint": properties.LeadWait = value; break;
                            case "UseSoundParameters": properties.UseSoundParameters = value; break;
                            case "bEnabled": properties.Enabled = value; break;
                            case "bSendEventOnEvent": properties.SendEventOnEvent = value; break;
                            case "bDoActionWhenTriggered": properties.DoActionWhenTriggered = value; break;
                            case "bOmniGridMover": properties.OmniGridMover = value; break;
                            case "bEnableOnEvent": properties.PadWaitForEvent = value; break;
                            case "bTriggerOnceOnly": properties.OnceOnly = value; break;
                            case "bTT_CP_EventMustMatchTag": properties.MatchTag = value; break;
                        }
                        continue;
                    }
                    int arrayIndex = 0;
                    if ((info & 128) != 0)
                    {
                        int first = reader.ReadByte();
                        if (first < 128) arrayIndex = first;
                        else if (first < 192) arrayIndex = ((first & 127) << 8) | reader.ReadByte();
                        else arrayIndex = ((first & 63) << 24) | (reader.ReadByte() << 16) |
                            (reader.ReadByte() << 8) | reader.ReadByte();
                    }
                    long end = reader.BaseStream.Position + size;
                    if (properties.Diffindo!=null)
                    {
                        long start=reader.BaseStream.Position;
                        properties.Diffindo.Read(package,reader,name);
                        reader.BaseStream.Position=start;
                    }
                    if (end > reader.BaseStream.Length) throw new InvalidDataException(actor.Name);
                    if (name == "theSpiders" && typeName == "SpiderSpawner" && arrayIndex < 5)
                    {
                        if (properties.SpiderVariants == null) properties.SpiderVariants = new byte[5][];
                        properties.SpiderVariants[arrayIndex] = reader.ReadBytes(size);
                    }
                    if (name == "spiderAnchorRatio" && type == 2) properties.AragogAnchorRatio=reader.ReadInt32();
                    if (name == "smallSpiderIncrement" && type == 2) properties.AragogSpiderIncrement=reader.ReadInt32();
                    if (name == "numSmallSpiders" && type == 2) properties.SmallSpiderCount=reader.ReadInt32();
                    if (name == "numLargeSpiders" && type == 2) properties.LargeSpiderCount=reader.ReadInt32();
                    if (name == "numSpiders" && type == 2) properties.SpawnerSpiderCount=reader.ReadInt32();
                    if (name == "bSmallSpiders" && type == 1) properties.SmallSpiders=reader.ReadByte()!=0;
                    if (name == "checkSpiderTime" && type == 4) properties.SpiderCheckTime=reader.ReadSingle();
                    if (name == "theAnchors" && typeName == "AragogAttendentSpawner" && size == 152 && arrayIndex < 8)
                    {
                        if (properties.AragogWaves == null) properties.AragogWaves = new byte[8][];
                        properties.AragogWaves[arrayIndex] = reader.ReadBytes(size);
                    }
                    if (name == "DamagePerSec" && type == 2) properties.ZoneDamage = reader.ReadInt32();
                    if (type == 2 && name.Length == 7 && name.StartsWith("Damage", System.StringComparison.Ordinal) &&
                        name[6] >= '1' && name[6] <= '3')
                    {
                        properties.WillowDamage ??= new int?[3];
                        properties.WillowDamage[name[6] - '1'] = reader.ReadInt32();
                    }
                    if (name == "eHouse" && type == 1) properties.DuelHouse = reader.ReadByte();
                    if (name == "CharacterSells" && type == 1) properties.CharacterSells = reader.ReadByte();
                    if (name == "VendorDialogSet" && type == 1) properties.VendorDialogSet = reader.ReadByte();
                    if (name == "DuelRank" && type == 2) properties.VendorDuelRank = reader.ReadInt32();
                    if (name == "nLureDistance" && type == 2) properties.VendorLureDistance = reader.ReadInt32();
                    if (type == 2 && (name.StartsWith("nPrice", System.StringComparison.Ordinal) ||
                        name.StartsWith("nFMucusInventory", System.StringComparison.Ordinal) ||
                        name.StartsWith("nWBarkInventory", System.StringComparison.Ordinal)))
                    {
                        properties.SetVendorNumber(name, reader.ReadInt32());
                    }
                    if (name == "fWaitTime" && type == 4) properties.BookWait = reader.ReadSingle();
                    if (name == "fBobAmount" && type == 4) properties.BookBob = reader.ReadSingle();
                    if (name == "SnitchLessonTime" && type == 2) properties.SnitchLessonSeconds = reader.ReadInt32();
                    if (name == "MockGameTime" && type == 2) properties.MockGameSeconds = reader.ReadInt32();
                    if (name == "MatchEvents_Final" && type == 10)
                    {
                        properties.LeagueTrenchEvent = package.Names[UnrealPackage.Compact(reader)];
                        properties.LeagueFinalWon = package.Names[UnrealPackage.Compact(reader)];
                        properties.LeagueFinalLost = package.Names[UnrealPackage.Compact(reader)];
                        properties.LeagueFinalDied = package.Names[UnrealPackage.Compact(reader)];
                        properties.LeagueFinalEnd = package.Names[UnrealPackage.Compact(reader)];
                    }
                    if (name == "MatchEvents" && type == 10 &&
                        (package.ClassName(actor) == "QuidditchDirector" || package.ClassName(actor) == "QuidditchLessonDirector"))
                    {
                        properties.MockWonEvent = package.Names[UnrealPackage.Compact(reader)];
                        properties.MockLostEvent = package.Names[UnrealPackage.Compact(reader)];
                        properties.LeagueDied = package.Names[UnrealPackage.Compact(reader)];
                        properties.MockEndEvent = package.Names[UnrealPackage.Compact(reader)];
                    }
                    if (name == "SnitchLessonEvents" && type == 10)
                    {
                        properties.SnitchCaughtEvent = package.Names[UnrealPackage.Compact(reader)];
                        properties.SnitchEndEvent = package.Names[UnrealPackage.Compact(reader)];
                    }
                    if (properties.Spawner != null)
                    {
                        long start = reader.BaseStream.Position;
                        properties.Spawner.Read(package,reader,name,arrayIndex);
                        reader.BaseStream.Position = start;
                    }
                    if (properties.CreatureGenerator != null)
                    {
                        long position = reader.BaseStream.Position;
                        properties.CreatureGenerator.Read(package, reader, name, arrayIndex, type);
                        reader.BaseStream.Position = position;
                    }
                    if (properties.Elevator != null)
                    {
                        long start = reader.BaseStream.Position;
                        properties.Elevator.Read(name, type, arrayIndex, reader);
                        reader.BaseStream.Position = start;
                    }
                    if (name.Length == 11 && name.StartsWith("Root") && name.EndsWith("Timing") && size == 16 &&
                        name[4] >= '1' && name[4] <= '3' && (uint)arrayIndex < 10)
                    {
                        if (properties.WillowTiming == null) properties.WillowTiming = new Vector4?[3,10];
                        properties.WillowTiming[name[4]-'1',arrayIndex] = new Vector4(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
                    }
                    if (type == 6)
                    {
                        string value = package.Names[UnrealPackage.Compact(reader)];
                        switch (name)
                        {
                            case "Path": if (arrayIndex == 0) properties.QuidditchFlightPath = value; break;
                            case "PuzzleName": properties.PuzzleName = value; break;
                            case "AttachTag": properties.AttachTag = value; break;
                            case "ReturnGroup": properties.MoverReturnGroup = value; break;
                            case "DamageType": properties.ZoneDamageType = value; break;
                            case "Tags":
                                if (properties.PicturePuzzle != null && (uint)arrayIndex < 8) properties.PicturePuzzle.Tags[arrayIndex] = value;
                                break;
                            case "OutEvents":
                                if ((uint)arrayIndex < 16)
                                {
                                    if (properties.OutEvents == null) properties.OutEvents = new string[16];
                                    properties.OutEvents[arrayIndex] = value;
                                }
                                break;
                            case "DestPatrolPoint_ObjectName": properties.PatrolDestination = value; break;
                            case "firstPatrolPointObjectName": properties.FirstPatrolPoint = value; break;
                            case "SplinePathName": properties.SplinePathName = value; break;
                            case "FirstSplinePoint": properties.FirstSplinePoint = value; break;
                            case "AnimSequence": properties.AnimSequence = value; break;
                            case "WalkAnimName": properties.WalkAnimName = value; break;
                            case "HedwigPaths":
                                if ((uint)arrayIndex < 5)
                                {
                                    if (properties.HedwigPaths == null) properties.HedwigPaths = new string[5];
                                    properties.HedwigPaths[arrayIndex] = value;
                                }
                                break;
                            case "PatrolAnim": properties.SplinePatrolAnimation = value; break;
                            case "PauseAnim": properties.PatrolPauseAnim = value; break;
                            case "BaseWatchAnim":
                                if ((uint)arrayIndex < 3)
                                    (properties.WatchAnimations ??= new string[3])[arrayIndex] = value;
                                break;
                            case "patrolPointTag": properties.PixiePatrolPointTag = value; break;
                            case "RunAnimName": properties.RunAnimName = value; break;
                            case "NavPoint_MoveTagName": properties.RailTag = value; break;
                            case "NavPoint_HarryDistanceTagName": properties.HarryRailTag = value; break;
                            case "EventName": properties.DespawnEvent = value; break;
                            case "BaseAlarmAnim":
                                if ((uint)arrayIndex < 3)
                                    (properties.AlarmAnimations ??= new string[3])[arrayIndex] = value;
                                break;
                            case "TrigEventWhenDefeated2": properties.BossSecondDefeatedEvent = value; break;
                            case "TrigEventWhenDefeated": properties.BossDefeatedEvent = value; break;
                            case "TriggerToSendOnFirstThrow": properties.FirstThrowEvent = value; break;
                            case "IdleAnimName": properties.IdleAnimName = value; break;
                            case "Group": properties.Group = value; break;
                            case "Tag": properties.Tag = value; break;
                            case "nameShape": if (properties.Lesson != null) properties.Lesson.Board = value; break;
                            case "nameCutCam": if (properties.Lesson != null) properties.Lesson.Camera = value; break;
                            case "nameSplinePath": if (properties.Lesson != null) properties.Lesson.Path = value; break;
                            case "nameIPStart": if (properties.Lesson != null) properties.Lesson.Start = value; break;
                            case "EventTimeUp": if (properties.Challenge != null) properties.Challenge.TimeUp = value; break;
                            case "EventTimeUpRestart": if (properties.Challenge != null) properties.Challenge.Restart = value; break;
                            case "EventRunningOutOfTime": if (properties.Challenge != null) properties.Challenge.Warning = value; break;
                            case "nameIPEnd": if (properties.Lesson != null) properties.Lesson.End = value; break;
                            case "WonEventName": properties.DuelWonEvent = value; break;
                            case "LostEventName": properties.DuelLostEvent = value; break;
                            case "NextPatrol_ObjectName": properties.NextPatrolName = value; break;
                            case "Event": properties.Event = value; break;
                            case "EventToSendOnPickup": properties.EventToSendOnPickup = value; break;
                            case "InitialState": properties.InitialState = value; break;
                        }
                    }
                    if (name == "ClassProximityType" && (type == 5 || type == 8))
                        properties.ClassProximityType = package.ObjectName(UnrealPackage.Compact(reader));
                    if (type == 1 && name == "NumToCount") properties.CountLimit = reader.ReadByte();
                    if (type == 13 && (name == "ExcludeGameStates" || name == "CountMessage" || name == "CompleteMessage" || name == "Message" || name == "NextLevelName" || name == "NewMapName" || name == "FileName" || name == "CutName" ||
                        name == "GroupName" || name == "Song" || name == "PreviousLevelName" || name == "LevelEnterText" || name == "aThreadScripts" || name == "BumpLineSet" || name == "BumpLineSetPrefix" ||
                        name == "strVendorOwnedAfterGState" || name == "BaseAlarmSound" || name == "BaseWatchSound"))
                    {
                        int length = UnrealPackage.Compact(reader);
                        int bytes = length < 0 ? checked(-2 * length) : length;
                        if (bytes > end - reader.BaseStream.Position) throw new InvalidDataException(name);
                        var text = (length < 0 ? System.Text.Encoding.Unicode : System.Text.Encoding.GetEncoding(28591))
                            .GetString(reader.ReadBytes(bytes)).TrimEnd('\0');
                        if (name == "GroupName") properties.SpiderGroup = text;
                        else if (name == "NewMapName") properties.NewMapName = text;
                        else if (name == "NextLevelName") properties.NextLevelName = text;
                        else if (name == "ExcludeGameStates") properties.ExcludeGameStates = text;
                        else if (name == "CountMessage") properties.CountMessage = text;
                        else if (name == "CompleteMessage") properties.CompleteMessage = text;
                        else if (name == "Message") properties.TriggerMessage = text;
                        else if (name == "CutName") properties.CutName = text;
                        else if (name == "BumpLineSet") properties.BumpLineSet = text;
                        else if (name == "BumpLineSetPrefix") properties.BumpLinePrefix = text;
                        else if (name == "BaseWatchSound")
                        {
                            if ((uint)arrayIndex < 3)
                                (properties.WatchLines ??= new string[3])[arrayIndex] = text;
                        }
                        else if (name == "BaseAlarmSound")
                        {
                            if ((uint)arrayIndex < 3)
                                (properties.AlarmLines ??= new string[3])[arrayIndex] = text;
                        }
                        else if (name == "strVendorOwnedAfterGState") properties.CardVendorState = text;
                        else if (name == "Song") properties.Song = text;
                        else if (name == "PreviousLevelName") properties.PreviousLevelName = text;
                        else if (name == "LevelEnterText") properties.LevelEnterText = text;
                        else if (name == "aThreadScripts")
                        {
                            if (properties.EmbeddedThreads == null)
                                properties.EmbeddedThreads = new System.Collections.Generic.SortedDictionary<int, string>();
                            properties.EmbeddedThreads[arrayIndex] = text;
                        }
                        else properties.FileName = text;
                    }

                    if (properties.Loot != null && (uint)arrayIndex < 8)
                    {
                        if (name == "iNumberOfBeans" && type == 2) properties.Loot.Count = reader.ReadInt32();
                        if (name == "EjectedObjects" && type == 5)
                            properties.Loot.Classes[arrayIndex] = package.ObjectName(UnrealPackage.Compact(reader));
                        if (name == "ObjectStartPoint" && type == 10 && size == 12)
                            properties.Loot.Points[arrayIndex] = ContainerLoot.Vector(reader.ReadBytes(12));
                        if (name == "ObjectStartVelocity" && type == 10 && size == 12)
                            properties.Loot.Velocities[arrayIndex] = ContainerLoot.Vector(reader.ReadBytes(12));
                    }
                    if (name == "ParticlesWaitingTime" && type == 4) properties.TransformationWait = reader.ReadSingle();
                    if (name == "Particles" && (type == 5 || type == 8))
                        properties.TransformationParticles = package.ObjectName(UnrealPackage.Compact(reader));
                    if (name == "SpawnClass" && (type == 5 || type == 8)) properties.SpawnClass = UnrealPackage.Compact(reader);
                    if (name == "attachedParticleClass" && (type == 5 || type == 8) && (uint)arrayIndex < ParticleAttachmentSlots)
                    {
                        int reference = UnrealPackage.Compact(reader);
                        properties.SetParticleAttachment(arrayIndex, reference == 0 ? null : package.ObjectName(reference));
                    }
                    if (spawnTrigger && type == 4 && size == sizeof(float))
                    {
                        if (name == "fVelocityModifier") properties.SpawnVelocityMultiplier = reader.ReadSingle();
                        if (name == "fAdditionalZVelocity") properties.SpawnExtraHeightVelocity = reader.ReadSingle();
                    }
                    if (name == "OpeningSound" && type == 5) properties.OpeningSound = UnrealPackage.Compact(reader);
                    if (name == "Base" && (type == 5 || type == 8)) properties.AttachmentBase = UnrealPackage.Compact(reader);
                    if (name == "Sound" && type == 5) properties.SoundReference = UnrealPackage.Compact(reader);
                    if (name == "AmbientSound" && type == 5) properties.AmbientSound = UnrealPackage.Compact(reader);
                    if (name == "SoundPitch" && type == 4) properties.SoundPitch = reader.ReadSingle();
                    if (name == "SoundRadiusMultiplier" && type == 4) properties.SoundRadiusMultiplier = reader.ReadSingle();
                    if (name == "SoundVolume" && type == 4) properties.SoundVolume = reader.ReadSingle();
                    if (name == "SoundRadius" && type == 4) properties.SoundRadius = reader.ReadSingle();
                    if (type == 5 && (name == "MultiSkins" || name == "Skin" || name == "Texture"))
                    {
                        int reference = UnrealPackage.Compact(reader);
                        if (reference < -package.Imports.Length || reference > package.Exports.Length ||
                            reader.BaseStream.Position != end) throw new InvalidDataException(actor.Name + "." + name);
                        int slot = name == "MultiSkins" ? arrayIndex : name == "Skin" ? -1 : -2;
                        properties.SkinPackage = package;
                        if (properties.SkinOverrides == null)
                            properties.SkinOverrides = new System.Collections.Generic.Dictionary<int,int>();
                        properties.SkinOverrides[slot] = reference;
                    }
                    if (properties.Challenge != null && type == 2)
                    {
                        switch (name)
                        {
                            case "nMaxScore": properties.Challenge.Max = reader.ReadInt32(); break;
                            case "nStartScore": properties.Challenge.Start = reader.ReadInt32(); break;
                            case "nMaxHousePoints": properties.Challenge.Points = reader.ReadInt32(); break;
                            case "nWarnTimeAlmostUp": properties.Challenge.WarnAt = reader.ReadInt32(); break;
                            case "STAR_VALUE": properties.Challenge.StarValue = reader.ReadInt32(); break;
                        }
                    }
                    if (properties.PicturePuzzle != null && type == 2 && name == "KeyFrames" && (uint)arrayIndex < 8) properties.PicturePuzzle.Keys[arrayIndex] = reader.ReadInt32();
                    if (properties.PicturePuzzle != null && type == 4 && name == "fWaitTime") properties.PicturePuzzle.Interval = reader.ReadSingle();
                    if (name == "flashTiming" && type == 4 && (uint)arrayIndex < 5)
                    {
                        if (properties.FlashTiming == null) properties.FlashTiming = new float[5];
                        properties.FlashTiming[arrayIndex] = reader.ReadSingle();
                    }
                    if (name == "OutDelays" && type == 4 && (uint)arrayIndex < 8)
                    {
                        if (properties.OutDelays == null) properties.OutDelays = new float[8];
                        properties.OutDelays[arrayIndex] = reader.ReadSingle();
                    }
                    if (name == "Id" && type == 2) properties.WizardCardId = reader.ReadInt32();
                    if (name == "StartMixOn" && type == 1) properties.StartMixOn = reader.ReadByte();
                    if (name == "FlyOffYawOffset" && type == 2) properties.GrateFlyOffYaw = reader.ReadInt32();
                    if (name == "fDamageAmount" && type == 4) properties.ImpDamage = reader.ReadSingle();
                    if (name == "AnimFrame" && type == 4) properties.AnimFrame = reader.ReadSingle();
                    if (name == "AnimRate" && type == 4) properties.AnimRate = reader.ReadSingle();
                    if (name == "Opacity" && type == 4) properties.Opacity = reader.ReadSingle();
                    if (name == "NormalSpeed" && type == 4) properties.SpiderNormalSpeed = reader.ReadSingle();
                    if (name == "leaveDeadSpider" && type == 4) properties.SpiderCorpseSeconds = reader.ReadSingle();
                    if (name == "jumpingDistanceFromHarry" && type == 4 && size == 4) properties.SpiderPreAttackDistance = reader.ReadSingle() * .0254f;
                    if (name == "jumpDistance" && type == 4 && size == 4) properties.SpiderWallJumpDistance = reader.ReadSingle() * .0254f;
                    if (name == "forwardDistance" && type == 4) properties.SpiderForwardDistance = reader.ReadSingle() * .0254f;
                    if (name == "attackSpeed" && type == 4) properties.SpiderAttackSpeed = reader.ReadSingle();
                    if (name == "SightRadius" && type == 4)
                        properties.SpiderSightRadius = properties.PigSightRadius = reader.ReadSingle();
                    if (type == 2)
                    {
                        switch (name)
                        {
                            case "SpikeDamage": properties.SpikeDamage = reader.ReadInt32(); break;
                            case "SpikeLift": properties.SpikeLift = reader.ReadInt32(); break;
                            case "SpikeSpeed": properties.SpikeSpeed = reader.ReadInt32(); break;
                            case "NumberOfSpikes": properties.NumberOfSpikes = reader.ReadInt32(); break;
                        }
                    }
                    if (name == "nNormalBodyDamage" && type == 2) properties.SnailBodyDamage = reader.ReadInt32();
                    if (name == "nRamBodyDamage" && type == 2) properties.SnailRamDamage = reader.ReadInt32();
                    if (name == "nBumpRetreatMin" && type == 2) properties.SnailRetreatMin = reader.ReadInt32();
                    if (name == "nBumpRetreatMax" && type == 2) properties.SnailRetreatMax = reader.ReadInt32();
                    if (name == "fGroundspeedRam" && type == 4) properties.SnailRamSpeed = reader.ReadSingle();
                    if (name == "fGroundspeedEcto" && type == 4) properties.SnailEctoPatrolSpeed = reader.ReadSingle();
                    if (name == "fGroundspeedEctoRam" && type == 4) properties.SnailEctoRamSpeed = reader.ReadSingle();
                    if (name == "fTrailDamageWait" && type == 4) properties.SnailDamageWait = reader.ReadSingle();
                    if (name == "durationNoSpikes" && type == 4)
                        properties.DurationNoSpikes = reader.ReadSingle();
                    if (name == "timeStunnedWhenHit" && type == 4) properties.SpiderStunSeconds = reader.ReadSingle();
                    if (name == "numSpellsDefault" && type == 2) properties.SpiderHitsToFlip = reader.ReadInt32();
                    if (name == "WakeUpDistance" && type == 2) properties.GoyleWakeDistance = reader.ReadInt32();
                    if (name == "SplineSpeed" && type == 4) properties.PawnSplineSpeed = reader.ReadSingle();
                    if (name == "DesiredSpeed" && type == 4) properties.SplinePointSpeed = reader.ReadSingle();
                    if (name == "numAttacksDefault" && type == 2) properties.PixieHits = reader.ReadInt32();
                    if (name == "timeStunned" && type == 4) properties.PixieStunSeconds = reader.ReadSingle();
                    if (name == "StayOnSplineDefault" && type == 4) properties.PixieStayOnSpline = reader.ReadSingle();
                    if (name == "StopAttackDistance" && type == 4) properties.PixieStopAttackDistance = reader.ReadSingle();
                    if (name == "encroachRadius" && type == 4) properties.PixieEncroachRadius = reader.ReadSingle();
                    if (name == "cloudDamage" && type == 4) properties.CloudDamage = reader.ReadSingle();
                    if (name == "cloudLifetime" && type == 4) properties.CloudLifetime = reader.ReadSingle();
                    if (name == "cloudRadius" && type == 4) properties.CloudRadius = reader.ReadSingle() * .0254f;
                    if (name == "cloudDamageInterval" && type == 4) properties.CloudDamageInterval = reader.ReadSingle();
                    if (name == "triggerCloudDistance" && type == 4) properties.CloudTriggerDistance = reader.ReadSingle() * .0254f;
                    if (name == "timeStunnedDefault" && type == 4) properties.ImpStunSeconds = reader.ReadSingle();
                    if (name == "timeWarningWhileCarried" && type == 4) properties.ImpCarryWarning = reader.ReadSingle();

                    if (name == "iLocation" && type == 2) properties.AnchorIndex = reader.ReadInt32();
                    if (name == "WebLifetime" && type == 4) properties.AragogWebLifetime = reader.ReadSingle();
                    if (name == "timeBetweenAttacks" && type == 4) properties.AragogAttackInterval = reader.ReadSingle();
                    if (name == "damageVulnerable" && type == 4) properties.AragogWeakDamage = reader.ReadSingle();
                    if (name == "BiteDamage" && type == 4) properties.AragogBiteDamage = reader.ReadSingle();
                    if (name == "BigBiteDamage" && type == 4) properties.AragogBigBiteDamage = reader.ReadSingle();
                    if (name == "iNumHitsToBeat" && type == 2) properties.BossHits = reader.ReadInt32();
                    if (name == "GroundSpeedEnd" && type == 4) properties.EndSpeed = reader.ReadSingle();

                    if (name == "fShrinkTime" && type == 4) properties.EctoShrink = reader.ReadSingle();
                    if (name == "fGrowTime" && type == 4) properties.EctoGrow = reader.ReadSingle();
                    if (name == "fxParticlesPerSecond" && type == 4) properties.EctoFxRate = reader.ReadSingle();
                    if (name == "fDamageTimer" && type == 4) properties.EctoInterval = reader.ReadSingle();
                    if (name == "iDamage" && type == 2) properties.EctoDamage = reader.ReadInt32();
                    if (name == "PickupFlyTo" && type == 1) properties.PickupFlyTo = reader.ReadByte();
                    if (name == "fTotalFlyTime" && type == 4) properties.PickupFlyTime = reader.ReadSingle();
                    if (name == "fMinFlyToHudScale" && type == 4) properties.PickupMinDrawScale = reader.ReadSingle();
                    if (name == "fMaxFlyToHudScale" && type == 4) properties.PickupMaxDrawScale = reader.ReadSingle();
                    if (name == "nPickupIncrement" && type == 2) properties.PickupIncrement = reader.ReadInt32();
                    if (name == "fFrogJumpRadius" && type == 4) properties.FrogJumpRadius = reader.ReadSingle() * .0254f;
                    if (name == "fJumpTime" && type == 4) properties.FrogJumpSeconds = reader.ReadSingle();
                    if (name == "startAttack" && type == 4) properties.BowtruckleAttackRange = reader.ReadSingle() * .0254f;
                    if (name == "startExcited" && type == 4) properties.BowtruckleTauntRange = reader.ReadSingle() * .0254f;
                    if (name == "travelFromHome" && type == 4) properties.BowtruckleWander = reader.ReadSingle() * .0254f;
                    if (name == "TauntProbability" && type == 4) properties.BowtruckleTauntChance = reader.ReadSingle();
                    if (name == "ThrowTime" && type == 4) properties.BowtruckleThrowTime = reader.ReadSingle();
                    if (name == "ThrowDelay" && type == 4) properties.BowtruckleThrowDelay = reader.ReadSingle();
                    if (name == "TwigScale" && type == 4) properties.BowtruckleTwigScale = reader.ReadSingle();
                    if (name == "BarkDist" && type == 10 && size == 8)
                    {
                        properties.BowtruckleBarkMin = reader.ReadSingle() * .0254f;
                        properties.BowtruckleBarkMax = reader.ReadSingle() * .0254f;
                    }
                    if (name == "Damage" && type == 10 && size == 8)
                    {
                        properties.BowtruckleContactDamage = reader.ReadInt32();
                        properties.BowtruckleTwigDamage = reader.ReadInt32();
                    }
                    if (name == "NumLimbs" && type == 2) properties.TentaculaLimbs = reader.ReadInt32();
                    if (name == "LimbDamageToHarry" && type == 2) properties.TentaculaLimbDamage = reader.ReadInt32();
                    if (name == "BulbDamageToHarry" && type == 2) properties.TentaculaBulbDamage = reader.ReadInt32();
                    if (name == "AttachRaduis" && type == 2) properties.TentaculaAttachDistance = reader.ReadInt32() * .0254f;
                    if (name == "TooClose" && type == 2) properties.TentaculaStopDistance = reader.ReadInt32() * .0254f;
                    if (name == "Scale" && type == 4) properties.TentaculaScale = reader.ReadSingle();
                    if ((name == "LimbTimeIdle" || name == "LimbTimeStunned") && type == 10 && size == 8)
                    {
                        float maximum = reader.ReadSingle(), minimum = reader.ReadSingle();
                        if (name == "LimbTimeIdle") properties.TentaculaLimbIdle = new Vector2(minimum, maximum);
                        else properties.TentaculaLimbStun = new Vector2(minimum, maximum);
                    }
                    if (name == "classStatusItem" && (type == 5 || type == 8))
                        properties.PickupStatusItem = package.ObjectName(UnrealPackage.Compact(reader));
                    if (name == "Mesh" && type == 5) properties.MeshOverride = UnrealPackage.Compact(reader);
                    if (name == "iNumSpellHitsToFlipDefault" && type == 2) properties.HitsToFlip = reader.ReadInt32();
                    if (name == "Next" && type == 5)
                    {
                        properties.HasNextInterpolationPoint = true;
                        properties.NextInterpolationPoint = package.ObjectName(UnrealPackage.Compact(reader));
                    }
                    if (name == "Brush" && type == 5) properties.Brush = UnrealPackage.Compact(reader);
                    if (name == "MoveTime" && type == 4) properties.MoveTime = reader.ReadSingle();
                    if (name == "fRaiseAmount" && type == 4) properties.PadRaise = reader.ReadSingle() * .0254f;
                    if (name == "fTimeToHitTarget" && type == 4) properties.PadTime = reader.ReadSingle();
                    if (name == "PadSpeed" && type == 4) properties.PadSpeed = reader.ReadSingle() * .0254f;
                    if ((name == "PadDir" || name == "ZoneGravity") && size == 12)
                    {
                        float x = reader.ReadSingle(), y = reader.ReadSingle(), z = reader.ReadSingle();
                        var direction = new Vector3(y,z,x);
                        if (name == "PadDir") properties.PadDirection = direction;
                        else properties.ZoneGravity = direction * .0254f;
                    }
                    if (name == "StayOpenTime" && type == 4) properties.StayOpenTime = reader.ReadSingle();
                    if (name == "KeyRot") properties.HasRotationKeys = true;
                    if ((name == "PrePivot" || (name == "KeyPos" && arrayIndex == 1)) && size == 12)
                    {
                        float x = reader.ReadSingle(), y = reader.ReadSingle(), z = reader.ReadSingle();
                        var offset = new Vector3(y, z, x) * .0254f;
                        if (name == "PrePivot") { properties.PrePivot = offset; properties.HasPrePivotOverride = true; }
                        else properties.SecondKey = offset;
                    }
                    if (type == 4 && size == 4)
                    {
                        if (name == "fStunDuration") properties.StunDuration = reader.ReadSingle();
                        if (name == "fTimeSpentOnBack") properties.TimeOnBack = reader.ReadSingle();
                        if (name == "fFlipPushForceXY") properties.FlipPushXY = reader.ReadSingle();
                        if (name == "fFlipPushForceZ") properties.FlipPushZ = reader.ReadSingle();
                        if (name == "LightRadius") properties.Radius = reader.ReadSingle();
                        if (name == "LightRadiusInner") properties.LightRadiusInner = reader.ReadSingle();
                        if (name == "Brightness") properties.LevelBrightness = reader.ReadSingle();
                        if (name == "ScaleGlow") properties.ScaleGlow = reader.ReadSingle();
                        if (name == "SpecularGlow") properties.SpecularGlow = reader.ReadSingle();
                        if (name == "fadetime") properties.ViewFadeTime = reader.ReadSingle();
                        if (name == "R") properties.ViewFade.r = Mathf.Clamp01(reader.ReadSingle() / 255f);
                        if (name == "G") properties.ViewFade.g = Mathf.Clamp01(reader.ReadSingle() / 255f);
                        if (name == "B") properties.ViewFade.b = Mathf.Clamp01(reader.ReadSingle() / 255f);
                        if (name == "A") properties.ViewFade.a = Mathf.Clamp01(reader.ReadSingle() / 255f);
                        if (name == "fDistanceCheck") properties.LumosDistance = reader.ReadSingle() * .0254f;
                        if (name == "fZDistanceCheck") properties.LumosZDistance = reader.ReadSingle() * .0254f;
                        if (name == "PauseTime") properties.PatrolPause = reader.ReadSingle();
                        if (name == "fWatchForHarryDist") properties.WatchDistance = reader.ReadSingle();
                        if (name == "fGroundspeedNormal") properties.SnailPatrolSpeed = reader.ReadSingle();
                        if (name == "Intellect") properties.DuelIntellect = reader.ReadSingle();
                        if (name == "GroundSpeed") properties.GroundSpeed = reader.ReadSingle();
                        if (name == "GroundWalkSpeed") properties.GroundWalkSpeed = reader.ReadSingle();
                        if (name == "GroundRunSpeed") properties.GroundRunSpeed = reader.ReadSingle();
                        if (name == "FinalGroundSpeed") properties.FinalGroundSpeed = reader.ReadSingle();
                        if (name == "fPatrolAnimRate") properties.PatrolAnimRate = reader.ReadSingle();
                        if (name == "ReTriggerDelay") properties.ReTriggerDelay = reader.ReadSingle();
                        if (name == "RepeatTriggerTime") properties.RepeatTriggerTime = reader.ReadSingle();
                        if (name == "FadeInTime") properties.FadeInTime = reader.ReadSingle();
                        if (name == "FadeOutTime") properties.FadeOutTime = reader.ReadSingle();
                        if (name == "Timestamp") properties.SongTimestamp = reader.ReadSingle();
                        if (name == "DrawScale") { properties.DrawScale = reader.ReadSingle(); properties.HasDrawScaleOverride = true; }
                        if (name == "CollisionRadius") { properties.CollisionRadius = reader.ReadSingle() * .0254f; properties.HasCollisionRadiusOverride = true; }
                        if (name == "MoveIncrement") properties.MoveIncrement = reader.ReadSingle() * .0254f;
                        if (name == "OmniGridSize") properties.OmniGridSize = reader.ReadSingle() * .0254f;
                        if (name == "DelayTime") properties.DelayTime = reader.ReadSingle();
                        if (name == "fDuration") properties.TimerDuration = reader.ReadSingle();
                        if (name == "GestureDistance") properties.GestureDistance = reader.ReadSingle() * .0254f;
                        if (name == "SizeModifier") properties.GestureSize = reader.ReadSingle();
                        if (name == "CollisionWidth") properties.CollisionWidth = reader.ReadSingle() * .0254f;
                        if (name == "CollisionHeight") { properties.CollisionHeight = reader.ReadSingle() * .0254f; properties.HasCollisionHeightOverride = true; }
                        if (name == "EyeHeight") properties.EyeHeight = reader.ReadSingle() * .0254f;
                        if (name == "SavedPrePivotZ") properties.SavedPrePivotZ = reader.ReadSingle() * .0254f;
                    }
                    if (properties.Lesson != null && size == 4)
                    {
                        if (name == "fWandSpeed" && type == 4) properties.Lesson.WandSpeed = reader.ReadSingle();
                        if (name == "nLevel" && type == 2) properties.Lesson.FirstRound = reader.ReadInt32();
                        if (name == "nMaxLoops" && type == 2 && (uint)arrayIndex < 3) properties.Lesson.Loops[arrayIndex] = reader.ReadInt32();
                    }
                    if (name == "Position" && type == 2 && size == 4) properties.PathIndex = reader.ReadInt32();
                    if (name == "DesiredMaxLightCount" && type == 2) properties.DesiredMaxLightCount = reader.ReadInt32();
                    if (name == "LightThreshold" && type == 2) properties.LightThreshold = reader.ReadInt32();
                    if ((name == "StartControlPoint" || name == "EndControlPoint") && type == 10 && size == 12)
                    {
                        float x = reader.ReadSingle(), y = reader.ReadSingle(), z = reader.ReadSingle();
                        var offset = new Vector3(y, z, x) * .0254f;
                        if (name == "StartControlPoint") properties.OutgoingControl = offset;
                        else properties.IncomingControl = offset;
                    }
                    if (name == "CentreOffset" && size == 12) properties.GestureCenter = ContainerLoot.Vector(reader.ReadBytes(12));
                    if (name == "attachedParticleOffset" && size == 12 && (type == 10 || type == 11) &&
                        (uint)arrayIndex < ParticleAttachmentSlots)
                        properties.SetParticleAttachmentOffset(arrayIndex, ContainerLoot.Vector(reader.ReadBytes(12)));
                    if (name == "Location" && size == 12)
                    {
                        float x = reader.ReadSingle(), y = reader.ReadSingle(), z = reader.ReadSingle();
                        properties.Position = new Vector3(y, z, x) * 0.0254f;
                    }
                    if (name == "Rotation" && size == 12)
                    {
                        const float degrees = 360f / 65536f;
                        int pitch = reader.ReadInt32(), yaw = reader.ReadInt32(), roll = reader.ReadInt32();
                        var angles = new Vector3(-pitch * degrees, yaw * degrees, -roll * degrees);
                        properties.Rotation = Quaternion.Euler(angles);
                        if (properties.Elevator != null) properties.Elevator.PlacedRotation = angles;
                    }
                    if (name == "RotationRate" && size == 12)
                    {
                        reader.ReadInt32();
                        properties.YawRate = reader.ReadInt32() * (360f / 65536f);
                    }
                    if (size == 1 && type == 1)
                    {
                        byte value = reader.ReadByte();
                        switch (name)
                        {
                            case "KeyNum": properties.KeyNum = value; break;
                            case "NumKeys": properties.NumKeys = value; break;
                            case "TellOtherTrigger": properties.TellOtherTrigger = value; break;
                            case "SoundRadius": properties.SoundRadius = value; break;
                            case "SoundVolume": properties.SoundVolume = value; break;
                            case "SoundPitch": properties.SoundPitch = value; break;
                            case "eVulnerableToSpell": properties.VulnerableToSpell = value; break;
                            case "ePreAttackAnim": properties.SpiderPreAttack = value; break;
                            case "Physics": properties.PhysicsMode = value; break;
                            case "LessonShape": if (properties.Lesson != null) properties.Lesson.Shape = value; break;
                            case "DirectionArrow": if (properties.LessonArrows != null && (uint)arrayIndex < 3) properties.LessonArrows[arrayIndex] = value; break;
                            case "CollideType": properties.CollideType = value; properties.HasCollideTypeOverride = true; break;
                            case "TriggerType": properties.TriggerType = value; break;
                            case "LightBrightness": properties.Brightness = value; break;
                            case "AmbientBrightness": properties.AmbientBrightness = value; break;
                            case "AmbientHue": properties.AmbientHue = value; break;
                            case "AmbientSaturation": properties.AmbientSaturation = value; break;
                            case "AmbientGlow": properties.AmbientGlow = value; break;
                            case "SpecularWidth": properties.SpecularWidth = value; break;
                            case "LightSource": properties.LightSource = value; break;
                            case "Style": properties.RenderStyle = value; break;
                            case "LightType": properties.LightType = value; break;
                            case "LightEffect": properties.LightEffect = value; break;
                            case "LightPeriod": properties.LightPeriod = value; break;
                            case "LightPhase": properties.LightPhase = value; break;
                            case "LightCone": properties.LightCone = value; break;
                            case "LightHue": properties.Hue = value; break;
                            case "LightSaturation": properties.Saturation = value; break;
                            case "LightRadius": properties.Radius = value; break;
                        }
                    }
                    reader.BaseStream.Position = end;
                }
            }
        }
        private static int ReadSize(BinaryReader reader, int code)
        {
            switch (code)
            {
                case 0: return 1;
                case 1: return 2;
                case 2: return 4;
                case 3: return 12;
                case 4: return 16;
                case 5: return reader.ReadByte();
                case 6: return reader.ReadUInt16();
                default:
                    int size = reader.ReadInt32();
                    if (size < 0) throw new InvalidDataException("Negative property size");
                    return size;
            }
        }
    }
}
