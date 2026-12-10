using System;
using System.Collections.Generic;
using System.IO;
using Hp2.Actors;
using Hp2.Cutscenes;
using Hp2.Dialogue;
using Hp2.Geometry;
using Hp2.Models;
using Hp2.Packages;
using Hp2.Player;
using Hp2.Preview;
using UnityEngine;
using NativeVector = System.Numerics.Vector3;
using Random = UnityEngine.Random;

namespace Hp2.Spells
{
    [DefaultExecutionOrder(110)]
    internal sealed class DuelEncounter : MonoBehaviour, Hp2.Player.IMapCheckpoint
    {
        private const float Unit = .0254f;
        private const float BoltHalfSize = 2f * Unit;
        private const float ActorTraceLookAhead = 2f * Unit;
        private static readonly Vector3 BoltExtent = Vector3.one * BoltHalfSize;
        private const string DefenceBone = "bip01 Spine1";
        private const string DefenceClip = "cast_Expelliarmus";
        private const string OffensiveClip = "duel_cast";
        private const string RivalCastClip = "Cast";
        private const float RivalCastReleasePhase = 20f / 33f;
        private static readonly bool TraceRivalCast = Array.IndexOf(Environment.GetCommandLineArgs(), "--verify-scenes") >= 0;
        private const string RictusempraReaction = "react_rictusempra";
        // The duplicate cases 24 and 25 at the end of the original switch are unreachable.
        private static readonly string[] GoyleHurtVoices =
        {
            "Adv7aSlyth_26", "Adv7aSlyth_26a", "Adv7aSlyth_26b",
            "Emote_13", "Emote_13a", "Emote_13b",
            "Adv7aSlyth_25", "Adv7aSlyth_25a", "Adv7aSlyth_25b", "Adv7aSlyth_25c",
            "Emote_14", "Emote_14a", "Emote_14b",
            "Emote_15", "Emote_15a", "Emote_15b",
            "Adv7aSlyth_27", "Adv7aSlyth_27a", "Adv7aSlyth_27b",
            "Adv7aSlyth_28", "Adv7aSlyth_28a", "Adv7aSlyth_28b",
            "Emote_16", "Emote_16a", "Emote_16b",
            "Emote_17"
        };
        private const byte DefenceSpell = 27;
        private const float ProjectileMaxSpeed = 2000f * Unit;
        private const string MimbleReactionClip = "mimblewimble";
        // AddToCastedSpellList uses an eight-slot array and clamps NumCastedSpells to seven.
        private const int VisibleCastSlots = 7;
        private int maxHealth;
        private enum OpponentAction { Patrol, Cast, Reflect, Hit, MimbleRetreat, Taunt }
        private sealed class Shot
        {
            public Vector3 position, direction;
            public Vector3? launchAcceleration;
            public float charge, speed, remaining;
            public byte spell;
            public bool fromHarry, afterResult;
            public Transform effect;
        }

        [Serializable]
        private sealed class SavedFlight
        {
            public Vector3 position, direction, acceleration;
            public float charge, speed, remaining;
            public byte spell;
            public bool fromHarry, hasAcceleration;
        }

        [Serializable]
        private sealed class SavedFlights
        {
            public List<SavedFlight> shots = new List<SavedFlight>();
        }

        public bool Active { get; private set; }
        public int OpponentHealth { get; private set; }
        public int SelectedSpell { get; private set; }
        public float Charge => charging && chargeEnabled ? Mathf.Clamp01((Time.time - chargeStarted) / chargeTime) : 0;

        private CharacterController harry;
        private CharacterModel model;
        private Transform rival;
        private StandardFollowCamera cameraRig;
        private PlayableHarryVisual visual;
        private SpellVisuals effects;
        private DuelCommentary commentary;
        private Hp2.Music.MapSoundEffects sounds;
        private MapParticleEffects nativeParticles;
        private AudioSource soundSource, rivalCastAudio;
        private AudioSource playerDuelVoice, playerHurtVoice, rivalHurtVoice;
        private string[] playerHurtSounds;
        private bool playerRictusempraCancelsAim, rivalRictusempraReaction;
        private MeshCollider world;
        private BspWorld duelBsp;
        private readonly HashSet<Collider> blockingBrushes = new HashSet<Collider>();
        private readonly List<(Transform Actor, ActorProperties Data, Renderer Renderer)> cursorActors = new();
        private const float CursorWallTolerance = 5f * Unit;
        private const float CursorRetreat = 8f * Unit;
        private float playerEyeHeight;
        private readonly RaycastHit[] projectileContacts = new RaycastHit[16];
        private CampaignState campaign;
        private Func<string,bool> dispatch;
        private string won, lost, gameData;
        private int difficulty, savedHealth;
        private bool finishingResult;
        private readonly List<Shot> bolts = new List<Shot>();
        private readonly List<Shot> playerTrackedSpells = new List<Shot>(VisibleCastSlots);
        private readonly float[] speeds = new float[2];
        private float chargeTime, intellect, radius, height, groundSpeed, lifetime, reach, autoHitDistance;
        private Transform playerShieldFx, rivalShieldFx, playerGlow, opponentGlow, rivalWand;
        private int glowChoice=-1, opponentGlowChoice=-1;
        private float minChargeScale,maxChargeScale;
        private float chargeStarted, rivalStarted, rivalTimer, playerStun, defenceLifetime, playerFlashUntil;
        private bool chargeEnabled, defenceHeld, playerDefending, playerShield;
        private bool playerCasting, castHeld, spellCyclePressed;
        private int playerOffensiveLaunches;
        private float rivalMimbleStunUntil, rivalMimbleReactionDeadline;
        private bool rivalMimbleReaction;
        private float nextDecision, forwardLimit, rivalEyeHeight;
        private int rivalCastPlayback;
        private bool rivalCastFinished;
        private Vector3 rivalStart, playerStart, destination;
        private int rivalSpell;
        private bool released, charging, moving, rivalSightBlocked;
        private OpponentAction action;

        internal static void Install(UnrealPackage map, Transform root, CampaignState campaign, Func<string,bool> dispatch)
        {
            foreach (var actor in LevelActors.InLevel(map))
            {
                if (map.ClassName(actor) != "Duellist") continue;
                var settings = new MapLightSettings(map);
                var data = settings.Read(actor);
                var node = root.gameObject.AddComponent<DuelEncounter>();
                node.campaign = campaign;
                node.rival = root.Find(actor.Name);
                node.dispatch = dispatch;
                node.harry = root.GetComponentInChildren<CharacterController>(true);
                node.visual = node.harry.GetComponent<PlayableHarryVisual>();
                node.sounds = root.GetComponent<Hp2.Music.MapSoundEffects>();
                node.nativeParticles = root.GetComponent<MapParticleEffects>();
                node.soundSource = root.gameObject.AddComponent<AudioSource>();
                node.soundSource.playOnAwake=false;
                node.world = root.Find("Map geometry").GetComponent<MeshCollider>();
                node.duelBsp = root.GetComponent<MapSceneContents>().Bsp;
                foreach (var mover in root.GetComponentsInChildren<MoverBrush>(true))
                    if (mover.ProjectileBlocker is MeshCollider brush) node.blockingBrushes.Add(brush);
                node.effects = new SpellVisuals(map,root);
                node.RegisterDuelCursorActors(map, root, settings);
                node.gameData = Directory.GetParent(Path.GetDirectoryName(map.Path)).FullName;
                var system = Path.Combine(node.gameData,"System");
                var game = UnrealPackage.Open(Path.Combine(system,"hgame.u"));
                var engine = UnrealPackage.Open(Path.Combine(system,"Engine.u"));
                PackageExport Find(UnrealPackage p,string cls) => Array.Find(p.Exports,e => e.ClassIndex==0 && e.Name.Equals(cls,StringComparison.OrdinalIgnoreCase));
                float Read(string cls,string key, float fallback = 0)
                {
                    var p = game;
                    var type = Find(p,cls);
                    while (type != null)
                    {
                        if (TaggedDefaults.TryFloat(p,type,key,out var f)) return f;
                        if (type.SuperIndex > 0) type = p.Exports[type.SuperIndex-1];
                        else if (type.SuperIndex < 0 && p != engine) { var name = p.ObjectName(type.SuperIndex); p=engine; type=Find(engine,name); }
                        else break;
                    }
                    return fallback;
                }
                node.playerHurtSounds = ReadHarryHurtSounds(game, Find(game, "harry"));
                var health = Find(game,"StatusItemHealth");
                TaggedDefaults.TryInt(game,health,"nUnitsPerIcon",out int perIcon);
                TaggedDefaults.TryInt(game,health,"nCurrCountPotential",out node.maxHealth);
                int bronzeCards=0;
                foreach(var card in game.Exports)
                    if(card.ClassIndex==0 && game.ObjectName(card.SuperIndex)=="BronzeCards" &&
                        TaggedDefaults.TryInt(game,card,"Id",out var id) && campaign.HasWizardCard(id)) bronzeCards++;
                node.maxHealth += (bronzeCards/10)*perIcon;
                var type = Find(game,"Duellist");
                TaggedDefaults.TryName(game,type,"WonEventName",out node.won);
                TaggedDefaults.TryName(game,type,"LostEventName",out node.lost);
                node.won = data.DuelWonEvent ?? node.won;
                node.lost = data.DuelLostEvent ?? node.lost;
                byte house=0;
                TaggedDefaults.TryByte(game,type,"eHouse",ref house);
                node.commentary=new DuelCommentary(game,type,data.DuelHouse ?? house,root.gameObject,node.gameData);
                node.radius = data.CollisionRadius;
                node.height = data.CollisionHeight;
                node.groundSpeed = (data.GroundSpeed ?? Read("Duellist","GroundSpeed")) * Unit;
                node.intellect = Mathf.Clamp01(data.DuelIntellect ?? Read("Duellist","Intellect"));
                node.chargeTime = Read("baseWand","fSpellChargeTimeSpan");
                node.minChargeScale=Read("baseWand","fSpellChargeStartScale");
                node.maxChargeScale=Read("baseWand","fSpellChargeEndScale");
                node.reach = Read("SpellCursor","fLOS_Distance") * Unit;
                node.autoHitDistance = Read("baseWand","fAutoHitDistance") * Unit;
                node.speeds[0] = Read("spellDuelRictusempra","Speed") * Unit;
                node.speeds[1] = Read("spellDuelMimblewimble","Speed") * Unit;
                node.lifetime = Read("baseSpell","SpellLifeTime");
                node.defenceLifetime = Read("spellDuelExpelliarmus", "SpellLifeTime", 1f);
                node.forwardLimit = Read("Duellist","fLimitInXDirection") * Unit;
                node.rivalEyeHeight = Read("Duellist", "EyeHeight") * Unit;
                node.playerEyeHeight = Read("harry", "EyeHeight") * Unit;
                node.difficulty = PlayerSettings.Difficulty;
                DuelHud.Install(node.gameObject,map.Path,() => node.Active,() => node.SelectedSpell,() => node.OpponentHealth*100f/node.maxHealth);
                return;
            }
        }

        private static string[] ReadHarryHurtSounds(UnrealPackage game, PackageExport harryType)
        {
            var sounds = new string[15]; // Harry.NUM_HURT_SOUNDS
            if (harryType == null) return sounds;
            for (int slot = 0; slot < sounds.Length; slot++)
            {
                if (!TaggedDefaults.TryObject(game, harryType, "HurtSound", out int sound, slot) || sound >= 0) continue;
                string key = game.ObjectName(sound);
                int outer = game.Imports[-sound - 1].OuterIndex;
                while (outer < 0)
                {
                    var name = game.Imports[-outer - 1];
                    if (name.OuterIndex == 0)
                    {
                        if (name.Name.Equals("HPSounds", StringComparison.OrdinalIgnoreCase)) sounds[slot] = key;
                        break;
                    }
                    key = name.Name + "." + key;
                    outer = name.OuterIndex;
                }
            }
            return sounds;
        }

        internal void Begin(CharacterModel opponent, StandardFollowCamera follow)
        {
            if (Active) return;
            Active = true;
            model = opponent;
            rival = opponent.transform.parent;
            rivalWand=PlayableHarryVisual.FindWeaponSocket(opponent);
            cameraRig = follow;
            savedHealth = campaign.Health;
            campaign.Health = OpponentHealth = maxHealth;
            playerStart = harry.transform.position;
            rivalStart = rival.position;
            playerStun = playerFlashUntil = 0f;
            defenceHeld = playerDefending = playerShield = false;
            playerCasting = castHeld = playerRictusempraCancelsAim = rivalRictusempraReaction = false;
            playerOffensiveLaunches = 0;
            charging = moving = rivalSightBlocked = false;
            rivalMimbleStunUntil = rivalMimbleReactionDeadline = 0f;
            rivalMimbleReaction = false;
            StartPatrol();
            commentary.Say(DuelCommentary.Moment.Intro);
            nextDecision = Time.time + model.SequenceDuration("duel_idle");
            Debug.Log($"Duel started: intellect={intellect}, charge={chargeTime}, speeds={speeds[0]}/{speeds[1]}, saved health={savedHealth}, Harry={playerStart}, opponent={rivalStart}");
        }

        private void StartPatrol()
        {
            action = OpponentAction.Patrol;
            rivalSightBlocked = false;
            rivalSpell = playerStun > Time.time ? 0 : Random.Range(0,2);
            rivalStarted = Time.time;
            rivalTimer = 0;
            model.SetIdle("duel_idle");
            model.PlaySequence("duel_charge",true,1,.3f);
        }

        internal void ApplyInput(bool press,bool release)
        {
            if (!Active || playerRictusempraCancelsAim) return;
            if (playerDefending)
            {
                if (press) defenceHeld = true;
                if (release) defenceHeld = false;
                return;
            }
            if (playerCasting)
            {
                if (press) castHeld = true;
                if (release) castHeld = false;
                return;
            }
            if (!PlayerSpellEnabled(SelectedSpell))
            {
                CancelPlayerCharge();
                return;
            }
            if (press) StartPlayerCharge();
            if (!release || !charging) return;
            float charge = Charge;
            charging = false;
            if (SelectedSpell == 2)
            {
                StartPlayerDefence();
                return;
            }
            StartPlayerOffence(SelectedSpell, charge);
        }

        private void StartPlayerOffence(int spell, float charge)
        {
            StopPlayerChargeAnimation();
            playerCasting = true;
            castHeld = false;
            float stunRemaining = playerStun - Time.time;
            if (stunRemaining <= 0f)
            {
                PlayOffenceCastSounds(spell);
                Shoot(true, spell, charge);
            }
            else if (stunRemaining > 1f)
            {
                int choice = Random.Range(0, 6);
                int voice = spell == 0 ? (choice < 2 ? 4 + choice : 10 + choice) : 6 + choice;
                PlayPlayerDuelVoice($"PC_Hry_HryDuelMW_{voice:00}", .75f, noOverride: true);
            }

            // Cast commits before PlayAnim and a synchronous contact can end the duel.
            if (!Active || !playerCasting) return;
            if (!visual || !visual.Model ||
                !visual.Model.PlayBoneSequence(DefenceBone, OffensiveClip, false, 1f, .3f, FinishPlayerOffence))
                FinishPlayerOffence();
        }

        private void FinishPlayerOffence()
        {
            if (!playerCasting) return;
            bool restart = castHeld;
            playerCasting = castHeld = false;
            StopPlayerOffenceAnimation();
            if (Active && restart) StartPlayerCharge();
        }

        private void StartPlayerCharge()
        {
            if (charging || !PlayerSpellEnabled(SelectedSpell)) return;
            if (SelectedSpell != 2) Sound(SelectedSpell == 1 ? "Dueling_MIM_buildup" : "spell_aim");
            ResetPlayerGlow();
            chargeEnabled = SelectedSpell != 2;
            chargeStarted = Time.time;
            charging = true;
            if (visual && visual.Model)
                visual.Model.PlayBoneSequence(DefenceBone, "duel_charge", true, 1f, .2f, null);
        }

        private void StartPlayerDefence()
        {
            StopPlayerChargeAnimation();
            Sound("Dueling_EXP_swoosh");
            playerDefending = true;
            defenceHeld = false;
            playerShield = Time.time >= playerStun;
            if (playerShield)
            {
                SpawnDefence(true);
            }
            else if (playerStun - Time.time > 1f)
                PlayPlayerDuelVoice($"PC_Hry_HryDuelMW_0{Random.Range(1, 4)}", .75f, noOverride: true);
            if (!visual || !visual.Model ||
                !visual.Model.PlayBoneSequence(DefenceBone, DefenceClip, false, 1f, .3f, FinishPlayerDefence))
                FinishPlayerDefence();
        }

        private void FinishPlayerDefence()
        {
            if (!playerDefending) return;
            StopDefenceAnimation(visual ? visual.Model : null);
            playerShield = playerDefending = false;
            bool restart = defenceHeld;
            defenceHeld = false;
            if (Active && restart) StartPlayerCharge();
        }

        private void PlayOffenceCastSounds(int spell)
        {
            if (commentary.BlocksPlayerCast) return;
            int voice = spell == 0 ? 6 : 8;
            PlayPlayerDuelVoice($"PC_Hry_SpellCast_0{voice}{(char)('a' + Random.Range(0, 3))}", .75f, noOverride: true);
            Sound(spell == 0 ? "cast_Rictusempra" : "cast_Mimblewimble");
        }

        private void PlayRivalCastSound(int spell)
        {
            if (!sounds) return;
            if (!rivalCastAudio)
                rivalCastAudio = Hp2.Music.MapSoundEffects.CreateActorSoundSource(rival.gameObject);
            string cue = spell == 0 ? "Magic_sfx.cast_Rictusempra" : "Magic_sfx.cast_Mimblewimble";
            // HPawn uses SLOT_None. Each release can play over the previous cue.
            bool played = sounds.PlayAt(rivalCastAudio, cue);
            if (TraceRivalCast)
            {
                string origin = rivalCastAudio.transform.position.ToString("F3", System.Globalization.CultureInfo.InvariantCulture);
                string audio = FormattableString.Invariant($"spatial={rivalCastAudio.spatialBlend:F2} pitch={rivalCastAudio.pitch:F2} radiusUU={rivalCastAudio.maxDistance / Unit:F0}");
                Debug.Log($"Duel rival cast sound spell={25 + spell} cue={cue} played={played} " +
                    $"frame={Time.frameCount} attached={rivalCastAudio.transform == rival} origin={origin} {audio}");
            }
        }

        private void Sound(string name) { if(sounds) sounds.PlayAt(soundSource,"Magic_sfx."+name); }

        private void PlayPlayerDuelVoice(string id, float gain, bool noOverride = false)
        {
            if (noOverride && ((playerDuelVoice && playerDuelVoice.isPlaying) ||
                (playerHurtVoice && playerHurtVoice.isPlaying))) return;
            if (playerDuelVoice) playerDuelVoice.Stop();
            if (playerHurtVoice) playerHurtVoice.Stop();
            if (DialoguePlayback.GetOrCreate(gameObject, gameData).TryStart(id, out playerDuelVoice, showSubtitle: false))
                playerDuelVoice.volume = gain;
        }


        internal void SelectSpell(int index, bool restartSelected = false)
        {
            if (!Active || Charge > 0f || (uint)index >= 3 || !PlayerSpellEnabled(index) ||
                (!restartSelected && index == SelectedSpell)) return;
            SelectedSpell=index;
            ResetPlayerGlow();
            Sound(index==0 ? "Dueling_switch2RIC" : index==1 ? "Dueling_switch2MIM" : "Dueling_switch2EXP");
        }

        internal void CancelPlayerCharge()
        {
            charging = defenceHeld = false;
            playerCasting = castHeld = false;
            StopPlayerChargeAnimation();
            StopPlayerOffenceAnimation();
        }

        private void StopPlayerOffenceAnimation()
        {
            if (visual && visual.Model)
                visual.Model.GetComponent<CutsceneBoneAnimation>()?.StopOwnedChannel(DefenceBone, OffensiveClip);
        }

        private void StopPlayerChargeAnimation()
        {
            if (visual && visual.Model)
                visual.Model.GetComponent<CutsceneBoneAnimation>()?.StopOwnedChannel(DefenceBone, "duel_charge");
        }
        private bool PlayerSpellEnabled(int index) => campaign.CanPlayerCast((byte)(25 + index), true);

        private void ReadPlayerSpellSelection()
        {
            if (Charge > 0f) return;
            if (Input.GetMouseButton(1) || Input.GetKey(KeyCode.Space))
                spellCyclePressed = true;
            else if (spellCyclePressed)
            {
                spellCyclePressed = false;
                CyclePlayerSpell();
            }
            else if (Input.GetKey(KeyCode.Alpha1)) SelectSpell(0, restartSelected: true);
            else if (Input.GetKey(KeyCode.Alpha2)) SelectSpell(1, restartSelected: true);
            else if (Input.GetKey(KeyCode.Alpha3)) SelectSpell(2, restartSelected: true);
        }

        private void CyclePlayerSpell()
        {
            for (int offset = 1; offset < 3; offset++)
            {
                int next = (SelectedSpell + offset) % 3;
                if (!PlayerSpellEnabled(next)) continue;
                SelectSpell(next);
                return;
            }
        }

        internal void ReportDefenceForVerification()
        {
            int shields = 0;
            foreach (var shot in playerTrackedSpells)
                if (shot.spell == DefenceSpell) shields++;
            Debug.Log($"MECH DUEL spell={SelectedSpell + 1} charge={Charge:F3} " +
                $"defending={playerDefending} shield={playerShield} stunned={Time.time < playerStun} " +
                $"flash={(playerShieldFx ? Mathf.Max(0f, playerFlashUntil - Time.time) : 0f):F3} " +
                $"trackedShields={shields} rivalAction={action} rivalFlash={rivalShieldFx != null} " +
                $"casting={playerCasting} charging={charging} castHeld={castHeld} launches={playerOffensiveLaunches} " +
                $"stunRemaining={Mathf.Max(0f, playerStun - Time.time):F3} " +
                $"playerRictus={ChannelActive(visual ? visual.Model : null, RictusempraReaction)} rivalRictus={rivalRictusempraReaction} " +
                $"playerHurtCue={CurrentCue(playerHurtVoice)} rivalHurtCue={CurrentCue(rivalHurtVoice)}");
            if (Active)
                Debug.Log($"MECH DUEL SIGHT centerClear={SightProbeClear(rival.position, HarryCenter)} " +
                    $"clear={RivalCanSeeHarry()} waiting={rivalSightBlocked} moving={moving} " +
                    $"rival={rival.position.ToString("F3")} harry={HarryCenter.ToString("F3")}");
        }

        internal int PlayerMaxHealth => maxHealth;
        internal void DebugLose() => Finish(false);

        private void Update()
        {
            if (!Active && bolts.Count == 0) return;
            if (Hp2.Player.CampaignPauseMenu.BlocksGameplayInput)
            {
                if (charging) CancelPlayerCharge();
                castHeld = defenceHeld = false;
                return;
            }
            if (Active) AdvanceDuel();
            // A result can remove defensive volumes during this traversal. Continue the
            // remaining offensive flights on the next tick without visiting stale indices.
            bool duelWasActive = Active;
            for (int i = bolts.Count - 1; i >= 0 && Active == duelWasActive; i--) AdvanceShot(i);
        }

        private void AdvanceDuel()
        {
            if (!PlayerSpellEnabled(SelectedSpell)) CyclePlayerSpell();
            ReadPlayerSpellSelection();
            if (playerDefending && !DefenceChannelActive(visual ? visual.Model : null)) FinishPlayerDefence();
            if (playerCasting && !ChannelActive(visual ? visual.Model : null, OffensiveClip))
                CancelPlayerCharge();
            if (playerRictusempraCancelsAim && !ChannelActive(visual ? visual.Model : null, RictusempraReaction))
                FinishPlayerRictusempraReaction();
            if (playerShieldFx && Time.time >= playerFlashUntil) DestroyEffect(ref playerShieldFx);
            if (!playerShieldFx)
                SetGlow(ref playerGlow, ref glowChoice, PlayerSpellEnabled(SelectedSpell) ? SelectedSpell : -1, HarryWandPoint, Charge);
            SetGlow(ref opponentGlow, ref opponentGlowChoice,
                action == OpponentAction.Hit || action == OpponentAction.Reflect ||
                action == OpponentAction.MimbleRetreat || action == OpponentAction.Taunt ? -1 : rivalSpell,
                RivalWandPoint, Mathf.Clamp01((Time.time - rivalStarted) / chargeTime));
            AdvanceOpponent();
        }

        private void LateUpdate()
        {
            if (!Active) return;

            // CharacterModel samples the rendered pose in its earlier LateUpdate.
            if (action == OpponentAction.Cast && !Hp2.Player.CampaignPauseMenu.BlocksGameplayInput)
                AdvanceRivalCastPlayback();
            if (!Active) return;
            if (playerGlow) playerGlow.position = HarryWandPoint;
            if (opponentGlow) opponentGlow.position = RivalWandPoint;
            if (playerShieldFx) playerShieldFx.position = HarryWandPoint;
            if (rivalShieldFx) rivalShieldFx.position = RivalWandPoint;
        }

        private static bool DefenceChannelActive(CharacterModel actor)
        {
            var channel = actor ? actor.GetComponent<CutsceneBoneAnimation>() : null;
            return channel && channel.HasOwnedChannel(DefenceBone, DefenceClip);
        }

        private static void StopDefenceAnimation(CharacterModel actor)
        {
            if (actor) actor.GetComponent<CutsceneBoneAnimation>()?.StopOwnedChannel(DefenceBone, DefenceClip);
        }

        private static void DestroyEffect(ref Transform effect)
        {
            if (effect)
            {
                effect.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(effect.gameObject);
            }
            effect = null;
        }

        private void ResetPlayerGlow()
        {
            DestroyEffect(ref playerGlow);
            DestroyEffect(ref playerShieldFx);
            glowChoice = -1;
        }

        private Transform CreateDefenceEffect(Vector3 point, bool flash)
        {
            string name = flash ? "Exep_Shield" : "duelExpelliarmus_fly";
            if (nativeParticles)
            {
                var effect = nativeParticles.CreateEmitter(name, transform, transform.InverseTransformPoint(point), true);
                if (effect) return effect;
            }
            return effects.WandEffect(DefenceSpell, point, flash);
        }

        private void SetGlow(ref Transform effect, ref int previous, int choice, Vector3 at, float charge)
        {
            if(previous!=choice)
            {
                if (previous == 2) DestroyEffect(ref effect);
                else if(effect) effects.Finish(effect,(byte)(25+previous),effect.position,false);
                effect = choice == 2 ? CreateDefenceEffect(at, false) :
                    choice >= 0 ? effects.WandEffect((byte)(25 + choice), at) : null;
                previous=choice;
            }
            if(!effect) return;
            effect.position=at;
            effect.localScale=Vector3.one*Mathf.Lerp(minChargeScale,maxChargeScale,charge);
        }

        private void AdvanceOpponent()
        {
            float now=Time.time;
            if (action == OpponentAction.Hit)
            {
                if (rivalMimbleReaction)
                {
                    if (now > rivalMimbleReactionDeadline || !ChannelActive(model, MimbleReactionClip))
                        FinishRivalMimbleReaction();
                }
                else if (rivalRictusempraReaction)
                {
                    if (now > rivalTimer || !ChannelActive(model, RictusempraReaction))
                        FinishRivalRictusempraReaction();
                }
                else if (now >= rivalTimer) StartPatrol();
                return;
            }
            if (action == OpponentAction.MimbleRetreat)
            {
                AdvanceMimbleRetreat(now);
                return;
            }
            if (action == OpponentAction.Taunt)
            {
                if (!CheckRivalSight(now))
                {
                    action = OpponentAction.Patrol;
                    rivalStarted = now;
                }
                return;
            }
            if (action == OpponentAction.Reflect)
            {
                if (!DefenceChannelActive(model)) FinishRivalDefence();
                return;
            }
            if (action == OpponentAction.Cast) return;
            if (rivalSpell == 2 && now - rivalStarted >= chargeTime) StartPatrol();
            if (rivalSpell != 2 && PlayerSpellApproachesRival())
            {
                rivalSpell = 2;
                rivalStarted = now;
            }
            if (rivalSpell == 2 && now - rivalStarted > chargeTime * .2f * (1f - intellect)
                && PlayerSpellIsNearRival())
            {
                StartRivalDefence();
                return;
            }
            if (!moving && now < nextDecision) return;
            if (!CheckRivalSight(now)) return;
            if (now < nextDecision) return;
            var position=rival.position;
            var player=harry.transform.position;
            if (moving)
            {
                rival.position=Vector3.MoveTowards(position,destination,groundSpeed*Time.deltaTime);
                if (rival.position==destination) moving=false;
                return;
            }
            if (Mathf.Abs(player.x-position.x)>harry.radius)
            {
                destination=new Vector3(player.x,position.y,position.z);
                model.PlaySequence(player.x>position.x ? "strafe_left" : "strafe_right",true,1,.1f);
                moving=true;
                return;
            }
            if (playerStun - now >= 1f + 4f * intellect &&
                Mathf.Abs(player.x - position.x) < harry.radius)
            {
                StartRivalTaunt();
                return;
            }
            float charge=Mathf.Clamp01((now-rivalStarted)/chargeTime);
            if (rivalSpell!=2 && charge>.25f*(2-intellect))
            {
                StartRivalCast();
                return;
            }
            // The native patrol occasionally steps half to one forward limit, alternating about StartLocation.
            nextDecision=now+.1f;
            if (Random.Range(0,5)==0)
            {
                float dir=position.z>=rivalStart.z ? -1f : 1f;
                destination=position+Vector3.forward*(dir*Random.Range(forwardLimit*.5f,forwardLimit));
                moving=true;
            }
        }

        private void StartRivalCast()
        {
            action = OpponentAction.Cast;
            rivalTimer = Time.time;
            released = false;
            rivalCastFinished = false;
            if (!model.PlaySequence(RivalCastClip, tween: .3f, onFinished: MarkRivalCastFinished, holdAtEnd: true))
            {
                StartPatrol();
                return;
            }
            rivalCastPlayback = model.PlaybackVersion;
            TraceRivalCastStage("begin");
        }

        private void ReleaseRivalCast()
        {
            if (released) return;
            released = true;
            TraceRivalCastStage("release");
            Shoot(false, rivalSpell, Mathf.Clamp01((Time.time - rivalStarted) / chargeTime));
        }

        private void MarkRivalCastFinished() => rivalCastFinished = true;

        private void AdvanceRivalCastPlayback()
        {
            if (model.PlaybackVersion != rivalCastPlayback)
            {
                StartPatrol();
                return;
            }

            // A long frame can cross both milestones. The callback only holds the final
            // pose; release and patrol still respect the duel's gameplay-input gate.
            if (model.PlayingNormalizedPhase >= RivalCastReleasePhase) ReleaseRivalCast();
            if (!rivalCastFinished || !Active || action != OpponentAction.Cast ||
                model.PlaybackVersion != rivalCastPlayback) return;
            TraceRivalCastStage("finish");
            StartPatrol();
        }

        private void TraceRivalCastStage(string stage)
        {
            if (TraceRivalCast)
                Debug.Log(FormattableString.Invariant($"Duel rival Cast {stage} phase={model.PlayingNormalizedPhase:F4} elapsed={Time.time - rivalTimer:F4}s"));
        }

        private bool CheckRivalSight(float now)
        {
            if (RivalCanSeeHarry())
            {
                if (rivalSightBlocked && action == OpponentAction.Patrol)
                    model.PlaySequence("duel_charge", true, 1f, .3f);
                rivalSightBlocked = false;
                return true;
            }

            if (!rivalSightBlocked) model.PlaySequence("duel_idle", true, .8f, .25f);
            rivalSightBlocked = true;
            moving = false;
            nextDecision = now + .05f;
            return false;
        }

        private bool RivalCanSeeHarry()
        {
            const float closeRange = 1000f * Unit;
            const float cornerRange = 500f * Unit;
            var origin = rival.position;
            var eye = origin + Vector3.up * rivalEyeHeight;
            var target = HarryCenter;
            float distanceSquared = (target - origin).sqrMagnitude;
            if (distanceSquared > closeRange * closeRange) return SightProbeClear(eye, target);
            if (SightProbeClear(eye, target + Vector3.up * (.4f * harry.height))) return true;
            if (distanceSquared > cornerRange * cornerRange) return false;

            // UE1 discards the two corners with the extreme squared distances from the world origin.
            float r = harry.radius;
            Span<Vector3> corners = stackalloc Vector3[4]
            {
                target + new Vector3(r, 0f, -r), target + new Vector3(r, 0f, r),
                target + new Vector3(-r, 0f, -r), target + new Vector3(-r, 0f, r)
            };
            int nearest = 0, farthest = 0;
            for (int i = 1; i < corners.Length; i++)
            {
                float distance = corners[i].sqrMagnitude;
                if (distance < corners[nearest].sqrMagnitude) nearest = i;
                if (distance > corners[farthest].sqrMagnitude) farthest = i;
            }
            for (int i = 0; i < corners.Length; i++)
                if (i != nearest && i != farthest && SightProbeClear(eye, corners[i])) return true;
            return false;
        }

        private bool SightProbeClear(Vector3 from, Vector3 to)
        {
            var direction = to - from;
            float distance = direction.magnitude;
            return distance <= 0f || !world.Raycast(new Ray(from, direction / distance), out _, distance);
        }

        private static bool ChannelActive(CharacterModel actor, string clip)
        {
            var channel = actor ? actor.GetComponent<CutsceneBoneAnimation>() : null;
            return channel && channel.HasOwnedChannel(DefenceBone, clip);
        }

        private static void StopMimbleReaction(CharacterModel actor)
        {
            if (actor) actor.GetComponent<CutsceneBoneAnimation>()?.StopOwnedChannel(DefenceBone, MimbleReactionClip);
        }

        private void FinishPlayerMimbleReaction() => StopMimbleReaction(visual ? visual.Model : null);

        private void StartRivalMimbleReaction()
        {
            rivalMimbleStunUntil = Time.time + 4f - 2f * intellect;
            if (rivalMimbleReaction && ChannelActive(model, MimbleReactionClip)) return;
            rivalMimbleReaction = true;
            action = OpponentAction.Hit;
            moving = false;
            model.SetIdle("duel_idle");
            model.PlaySequence("duel_idle", true, .8f, .25f);
            rivalMimbleReactionDeadline = Time.time + 2f;
            if (!model.PlayBoneSequence(DefenceBone, MimbleReactionClip, false, 1f, .3f, FinishRivalMimbleReaction))
                FinishRivalMimbleReaction();
        }

        private void FinishRivalMimbleReaction()
        {
            if (!rivalMimbleReaction) return;
            rivalMimbleReaction = false;
            StopMimbleReaction(model);
            if (!Active) return;
            if (Time.time >= rivalMimbleStunUntil)
            {
                StartPatrol();
                return;
            }
            action = OpponentAction.MimbleRetreat;
            moving = false;
            nextDecision = Time.time;
        }

        private void AdvanceMimbleRetreat(float now)
        {
            if (now >= rivalMimbleStunUntil)
            {
                moving = false;
                StartPatrol();
                return;
            }
            if (!moving && now < nextDecision) return;
            var position = rival.position;
            var player = harry.transform.position;
            if (!CheckRivalSight(now)) return;
            if (moving)
            {
                var following = Vector3.MoveTowards(position, destination, groundSpeed * Time.deltaTime);
                var displacement = following - position;
                if (displacement.sqrMagnitude > 0f &&
                    world.Raycast(new Ray(position, displacement.normalized), out _, displacement.magnitude + radius))
                {
                    moving = false;
                    nextDecision = now + .05f;
                    model.PlaySequence("duel_idle", true, .8f, .25f);
                    return;
                }
                rival.position = following;
                moving = following != destination;
                if (!moving) model.PlaySequence("duel_idle", true, .8f, .25f);
                return;
            }
            float offset = 25f * (1f + intellect) * Unit;
            float candidate = player.x + (player.x > playerStart.x ? -offset : offset);
            if (Mathf.Abs(player.x - position.x) > offset || Mathf.Approximately(candidate, position.x))
            {
                nextDecision = now + .05f;
                return;
            }
            destination = new Vector3(candidate, position.y, position.z);
            model.PlaySequence(candidate > position.x ? "strafe_left" : "strafe_right", true);
            moving = true;
            Debug.Log($"Duel Mimblewimble retreat x={position.x:F3}->{candidate:F3} stun={rivalMimbleStunUntil - now:F3}s");
        }

        private void StartRivalTaunt()
        {
            action = OpponentAction.Taunt;
            moving = false;
            string clip = Random.Range(0, 2) == 0 ? "taunt_1" : "taunt_2";
            if (!model.PlaySequence(clip, onFinished: FinishRivalTaunt)) FinishRivalTaunt();
        }

        private void FinishRivalTaunt()
        {
            if (Active && action == OpponentAction.Taunt) StartPatrol();
        }

        private bool PlayerSpellApproachesRival()
        {
            foreach (var bolt in playerTrackedSpells)
            {
                if (bolt.spell == DefenceSpell || bolt.direction.z == 0f) continue;
                var delta = rival.position - bolt.position;
                float t = delta.z / bolt.direction.z;
                if (t >= 0f && Mathf.Abs(bolt.direction.x * t - delta.x) < radius * (1f + .5f * intellect))
                    return true;
            }
            return false;
        }

        private bool PlayerSpellIsNearRival()
        {
            float reach = radius * (2f + 3f * intellect);
            foreach (var bolt in playerTrackedSpells)
            {
                Vector3 position = bolt.spell == DefenceSpell ? HarryWandPoint : bolt.position;
                if ((position - rival.position).sqrMagnitude < reach * reach) return true;
            }
            return false;
        }

        private void StartRivalDefence()
        {
            action = OpponentAction.Reflect;
            moving = false;
            if (opponentGlow)
            {
                var authored = opponentGlow.GetComponent<OriginalParticleEmitter>();
                if (authored) authored.Shutdown();
                else effects.Finish(opponentGlow, DefenceSpell, opponentGlow.position, false);
                opponentGlow = null;
            }
            opponentGlowChoice = -1;
            Sound("Dueling_EXP_swoosh");
            SpawnDefence(false);
            model.SetIdle("duel_idle");
            if (!model.PlayBoneSequence(DefenceBone, DefenceClip, false, 1f, .3f, FinishRivalDefence))
                FinishRivalDefence();
        }

        private void FinishRivalDefence()
        {
            if (action != OpponentAction.Reflect) return;
            StopDefenceAnimation(model);
            DestroyEffect(ref rivalShieldFx);
            if (Active) StartPatrol();
        }

        private void SpawnDefence(bool fromHarry)
        {
            AddShot(new Shot
            {
                fromHarry = fromHarry, spell = DefenceSpell, remaining = defenceLifetime,
                position = fromHarry ? HarryWandPoint : RivalWandPoint
            });
        }

        private Vector3 HarryCenter => harry.transform.TransformPoint(harry.center);
        private Vector3 HarryWandPoint => visual && visual.TryWandTip(out var tip) ? tip : HarryCenter;
        private Vector3 RivalWandPoint => rivalWand ? rivalWand.position - rivalWand.up * (20f * Unit) :
            rival.position + rival.forward * radius;

        private bool TryDuelSpawn(CharacterModel caster, Vector3 fallback, out Vector3 wand, out Vector3 start)
        {
            wand = fallback;
            if (caster && caster.TryGetWeaponFrame(out var pose))
            {
                wand = pose.position;
                Vector3 muzzle = wand + pose.rotation * Vector3.up * (20f * Unit);
                if (TryFindDuelSpawnSpot(muzzle, out start)) return true;
            }
            return TryFindDuelSpawnSpot(fallback, out start);
        }

        private bool TryFindDuelSpawnSpot(Vector3 requested, out Vector3 adjusted)
        {
            // SpawnActor checks the level hull first, then checks blocking actor encroachment.
            adjusted = requested;
            NativeVector center = ToNative(transform.InverseTransformPoint(requested));
            if (!duelBsp.TryFindSpawnSpot(center, new NativeVector(2f), TraceDuelSpawnMover, out var point))
                return false;
            if (point != center) adjusted = transform.TransformPoint(ToUnity(point));
            if (blockingBrushes.Count > 0)
                foreach (var obstacle in Physics.OverlapBox(adjusted, BoltExtent, Quaternion.identity,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                    if (blockingBrushes.Contains(obstacle)) return false;
            return true;
        }

        private (float time, NativeVector normal) TraceDuelSpawnMover(NativeVector start, NativeVector offset)
        {
            Vector3 delta = transform.TransformVector(ToUnity(offset));
            float distance = delta.magnitude;
            var ray = new Ray(transform.TransformPoint(ToUnity(start)), delta / distance);
            Vector3 normal = default;
            float closest = distance;
            foreach (var brush in blockingBrushes)
            {
                if (!brush.enabled || !brush.gameObject.activeInHierarchy ||
                    !brush.Raycast(ray, out var hit, closest) || hit.distance >= closest) continue;
                closest = hit.distance;
                normal = hit.normal;
            }
            return closest < distance
                ? (closest / distance, NativeVector.Normalize(ToNative(transform.InverseTransformDirection(normal))))
                : (1f, default);
        }

        private static NativeVector ToNative(Vector3 point) => new NativeVector(point.z, point.x, point.y) / Unit;
        private static Vector3 ToUnity(NativeVector point) => new Vector3(point.Y, point.Z, point.X) * Unit;

        private void RegisterDuelCursorActors(UnrealPackage map, Transform root, MapLightSettings settings)
        {
            foreach (var actor in LevelActors.InLevel(map))
            {
                if (map.ClassName(actor).Equals("harry", StringComparison.OrdinalIgnoreCase)) continue;
                var data = settings.Read(actor);
                if (!data.CollideActors || data.CollisionRadius <= 0f || data.CollisionHeight <= 0f) continue;
                if (!settings.IsSubclassOf(map, actor.ClassIndex, "Pawn") &&
                    !settings.IsSubclassOf(map, actor.ClassIndex, "GridMover") &&
                    !settings.IsSubclassOf(map, actor.ClassIndex, "spellTrigger")) continue;

                var placement = root.Find(actor.Name);
                if (placement)
                    cursorActors.Add((placement, data, placement.GetComponentInChildren<Renderer>(true)));
            }
        }

        private Vector3 TraceDuelCursor()
        {
            Vector3 origin = cameraRig.LookAt;
            Vector3 end = harry.transform.position + harry.transform.forward * reach;
            Vector3 retreat = (end - origin).normalized;
            Vector3 camera = cameraRig.transform.position;
            var initial = new Ray(camera, end - camera);
            float cameraDistance = Vector3.Distance(camera, end);
            if (ClipDuelCursorRay(initial, ref cameraDistance))
                end = initial.GetPoint(cameraDistance) + retreat * CursorWallTolerance;

            var ray = new Ray(origin, end - origin);
            float segmentDistance = Vector3.Distance(origin, end);
            float closest = segmentDistance;
            if (ClipDuelCursorRay(ray, ref closest))
                closest = Mathf.Min(segmentDistance, closest + CursorWallTolerance);
            foreach (var (actor, data, renderer) in cursorActors)
            {
                if (!actor || !actor.gameObject.activeInHierarchy || (renderer ? !renderer.enabled : data.Hidden)) continue;
                if (!ActorCollision.IntersectsSpellTarget(ray, new Pose(actor.position, actor.rotation), data,
                    0f, closest, out var enter)) continue;
                closest = enter;
                end = ray.GetPoint(enter);
            }
            return end - retreat * CursorRetreat;
        }

        private bool ClipDuelCursorRay(Ray ray, ref float distance)
        {
            bool hit = world.Raycast(ray, out var contact, distance);
            if (hit) distance = contact.distance;
            foreach (var brush in blockingBrushes)
            {
                if (!brush || !brush.enabled || !brush.gameObject.activeInHierarchy ||
                    !brush.Raycast(ray, out contact, distance)) continue;
                distance = contact.distance;
                hit = true;
            }
            return hit;
        }

        private void Shoot(bool fromHarry,int spell,float charge)
        {
            Vector3 start, direction;
            Vector3 wand = default, cursor = default;
            if (fromHarry)
            {
                var eye = harry.transform.position + Vector3.up * playerEyeHeight;
                if (!TryDuelSpawn(visual ? visual.Model : null, eye, out wand, out start)) return;
                direction = cameraRig.transform.forward;
                cursor = TraceDuelCursor();
            }
            else
            {
                // A non-player Pawn retries at its actor location. Both attempts use pawn rotation.
                if (!TryDuelSpawn(model, rival.position, out _, out start)) return;
                direction = rival.forward;
            }
            var shot=new Shot { fromHarry=fromHarry, spell=(byte)(25+spell), charge=charge,
                speed=speeds[spell]*(fromHarry ? 1 : difficulty==2 ? 2.5f : difficulty==1 ? 1.8f : 1f),
                position=start, direction=direction, remaining=lifetime };
            shot.effect=effects.CreateProjectile(shot.spell,start);
            if (shot.effect) shot.effect.rotation = Quaternion.LookRotation(direction);
            ScaleFlight(shot);
            if (fromHarry) playerOffensiveLaunches++;
            else PlayRivalCastSound(spell);
            Debug.Log($"Duel shot {(fromHarry ? "Harry" : "opponent")} {shot.spell} charge={charge:F2}");
            AddShot(shot);
            if (!fromHarry) return;
            // Harry casts first. The direct ProcessTouch leaves a reflected bolt at its muzzle.
            if (Vector3.Distance(wand, rival.position) < autoHitDistance &&
                !HandleDuelContact(bolts.Count - 1, shot, rival.position)) return;
            SetDuelDirection(shot, cursor - shot.position);

        }

        private void AddShot(Shot shot)
        {
            bolts.Add(shot);
            TrackPlayerShot(shot);
        }

        private void TrackPlayerShot(Shot shot)
        {
            if (shot.fromHarry && playerTrackedSpells.Count < VisibleCastSlots) playerTrackedSpells.Add(shot);
        }

        private void RemoveShot(int index, Shot shot)
        {
            bolts.RemoveAt(index);
            playerTrackedSpells.Remove(shot);
        }

        private void AdvanceShot(int index)
        {
            var shot=bolts[index];
            if (shot.spell == DefenceSpell)
            {
                shot.remaining -= Time.deltaTime;
                if (shot.remaining <= 0f) RemoveShot(index, shot);
                else shot.position = shot.fromHarry ? HarryWandPoint : RivalWandPoint;
                return;
            }
            float delta = Time.deltaTime;
            // The offensive StateFlying tick destroys expired bolts before physics or a touch.
            shot.remaining -= delta;
            if (shot.remaining < 0f)
            {
                RemoveShot(index, shot);
                effects.Finish(shot.effect, shot.spell, shot.position, false);
                return;
            }

            // StateFlying starts after any cast-time contact. Later seeks reset the velocity
            // from heading and nominal speed, but reflection keeps the first acceleration.
            Vector3 velocity = shot.direction * shot.speed;
            shot.launchAcceleration ??= velocity;
            velocity = Vector3.ClampMagnitude(velocity + shot.launchAcceleration.Value * delta, ProjectileMaxSpeed);
            var ray = new Ray(shot.position, velocity);
            float distance = velocity.magnitude * delta;
            Collider surface = FindBlockingSurface(ray, ref distance, out float actorTraceDistance);
            // Harry refuses touches after the result. A late player bolt can still
            // strike the defeated opponent without starting another duel reaction.
            bool liveContact = Active && !shot.afterResult;
            bool canTouch = liveContact || (!Active && shot.afterResult && shot.fromHarry && rival);
            float enter = 0f;
            bool contact = canTouch && IntersectsDuelParticipant(ray,
                shot.fromHarry ? rival.position : HarryCenter, shot.fromHarry ? radius : harry.radius,
                shot.fromHarry ? height : harry.height * .5f, distance, actorTraceDistance, out enter);
            shot.position=ray.GetPoint(contact ? enter : distance);
            if(shot.effect) shot.effect.position=shot.position;
            if (contact)
            {
                if (liveContact) HandleDuelContact(index, shot, shot.position);
                else
                {
                    RemoveShot(index, shot);
                    FinishDuelActorImpact(shot, shot.position);
                }
                return;
            }
            if (!surface) return;
            RemoveShot(index, shot);
            Collider brush = surface == world ? null : surface;
            bool ordinaryWall = !brush || !brush.GetComponentInParent<GridSpellMovers>();
            effects.Finish(shot.effect, shot.spell, shot.position, !ordinaryWall);
            if (ordinaryWall && (!nativeParticles || !nativeParticles.CreateEmitter("DustCloud02_small", transform,
                transform.InverseTransformPoint(shot.position), true)))
                effects.SpawnWallImpact(shot.spell, shot.position);
            if (brush)
                Debug.Log($"Duel brush impact caster={(shot.fromHarry ? "Harry" : "opponent")} spell={shot.spell} " +
                    $"mover={brush.transform.parent.name} position={shot.position:F3}");
        }

        private static float BspActorTraceDistance(float sweepHitDistance)
        {
            // Native BSP backs its reported hit point off by 0.5 UU before the actor trace is shortened.
            float backedOffDistance = Mathf.Max(0f, sweepHitDistance - .5f * Unit);
            return (backedOffDistance + 5f * Unit) * backedOffDistance / (backedOffDistance + .0001f * Unit);
        }

        private static bool IntersectsDuelParticipant(Ray ray, Vector3 center, float radius, float halfHeight,
            float distance, float actorTraceDistance, out float enter)
        {
            float sweepRadius = radius + BoltHalfSize;
            float sweepHalfHeight = halfHeight + BoltHalfSize;
            if (!ActorCollision.IntersectsCylinder(ray, center, sweepRadius, sweepHalfHeight, distance, out enter))
                return false;
            if (enter > 0f) return true;

            Vector3 offset = ray.origin - center;
            float planarDistanceSquared = offset.x * offset.x + offset.z * offset.z;
            float verticalDistance = Mathf.Abs(offset.y);
            if (planarDistanceSquared <= radius * radius && verticalDistance <= halfHeight) return true;

            // Native Time=0 touch in the added shell requires a strictly inward planar move.
            float planarApproach = (ray.direction.x * offset.x + ray.direction.z * offset.z) * actorTraceDistance;
            return planarDistanceSquared - sweepRadius * sweepRadius < Unit * Unit &&
                verticalDistance < sweepHalfHeight && planarApproach < -.1f * Unit * Unit;
        }

        private bool HandleDuelContact(int index, Shot shot, Vector3 hitPoint)
        {
            if (shot.fromHarry ? action == OpponentAction.Reflect : playerShield)
            {
                playerTrackedSpells.Remove(shot);
                shot.fromHarry=!shot.fromHarry;
                TrackPlayerShot(shot);
                SetDuelDirection(shot, (shot.fromHarry ? rival.position : HarryCenter) - shot.position);
                shot.charge=Mathf.Min(5,shot.charge+(5-shot.charge)*.1f);
                shot.speed=Mathf.Min(1000*Unit,shot.speed+(1000*Unit-shot.speed)*.25f);
                shot.remaining=lifetime;
                ScaleFlight(shot);
                Sound("Dueling_EXP_smack");
                FlashRebound(shot.fromHarry);
                Debug.Log($"Duel spell reflected by {(shot.fromHarry ? "Harry" : "opponent")}: spell={shot.spell}, " +
                    $"charge={shot.charge:F3}, speed={shot.speed:F3}, direction={shot.direction:F3}, lifetime={shot.remaining:F3}");
                return true;
            }

            RemoveShot(index, shot);
            Hit(shot);
            if (this && isActiveAndEnabled) FinishDuelActorImpact(shot, hitPoint);
            return false;
        }

        private void FinishDuelActorImpact(Shot shot, Vector3 hitPoint)
        {
            Transform target = shot.fromHarry ? rival : harry.transform;
            string particle = shot.spell == 25 ? "duelRictusempra_hit" : "duelMimblewimble_hit";
            Transform impact = target && nativeParticles
                ? nativeParticles.CreateCampaignSpellEmitter(particle, hitPoint, null) : null;
            effects.Finish(shot.effect, shot.spell, hitPoint, !impact);
            if (!impact || !impact.TryGetComponent<OriginalParticleEmitter>(out var emitter)) return;

            // The native hit handler updates the recipient's fTimeAfterHit before CreateHitEffects.
            float reaction = shot.fromHarry ? (shot.spell == 25 ? 1f : 4f - 2f * intellect) :
                playerStun - Time.time;
            emitter.SetDuelImpact(Mathf.Max(1f, reaction), ParticleChargeScale(shot.charge));
            emitter.FollowPawn(target, shot.fromHarry ? Vector3.zero : HarryCenter - target.position, false);
        }

        private static void SetDuelDirection(Shot shot, Vector3 direction)
        {
            shot.direction = direction.normalized;
            if (shot.effect && shot.direction.sqrMagnitude > 0f)
                shot.effect.rotation = Quaternion.LookRotation(shot.direction);
        }

        private Collider FindBlockingSurface(Ray ray, ref float distance, out float actorTraceDistance)
        {
            actorTraceDistance = distance + ActorTraceLookAhead;
            if (distance <= 0f) return null;

            // Both offensive bolts sweep their 2 UU half-extents through the BSP and blocking movers.
            int count = Physics.BoxCastNonAlloc(ray.origin, BoltExtent, ray.direction, projectileContacts,
                Quaternion.identity, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            var hits = projectileContacts;
            if (count == hits.Length)
            {
                hits = Physics.BoxCastAll(ray.origin, BoltExtent, ray.direction, Quaternion.identity,
                    distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                count = hits.Length;
            }
            Collider closest = null;
            for (int i = 0; i < count; i++)
            {
                var hit = hits[i];
                // The native actor trace retains lookahead and is shortened only by static BSP.
                if (hit.collider == world)
                    actorTraceDistance = Mathf.Min(actorTraceDistance, BspActorTraceDistance(hit.distance));

                if (hit.distance > distance) continue;
                if (hit.collider == world)
                {
                    if (hit.distance == distance && closest) continue;
                }
                else if (!blockingBrushes.Contains(hit.collider)) continue;

                distance = hit.distance;
                closest = hit.collider;
            }
            return closest;
        }

        private void ScaleFlight(Shot shot)
        {
            if (shot.charge > 0f) effects.ScaleDuelFlight(shot.spell, shot.effect, ParticleChargeScale(shot.charge));
        }

        private float ParticleChargeScale(float charge) => charge <= 0f ? 1f :
            charge > 1f ? maxChargeScale + charge : Mathf.Lerp(minChargeScale, maxChargeScale, charge);

        private void FlashRebound(bool byHarry)
        {
            if (byHarry)
            {
                PlayPlayerDuelVoice("PC_Hry_SpellCast_09" + (char)('a' + Random.Range(0, 3)), 1f);
                ResetPlayerGlow();
                playerShieldFx = CreateDefenceEffect(HarryWandPoint, true);
                playerFlashUntil = Time.time + 1f;
            }
            else
            {
                DestroyEffect(ref rivalShieldFx);
                rivalShieldFx = CreateDefenceEffect(RivalWandPoint, true);
            }
        }

        private static string CurrentCue(AudioSource source) => source && source.clip && source.isPlaying
            ? source.clip.name : "-";

        private static AudioSource CreateDuelHurtVoice(Transform actor)
        {
            var source = actor.gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 1f;
            source.rolloffMode = AudioRolloffMode.Linear;
            return source;
        }

        private void PlayHarryRictusempraHurt()
        {
            if (visual && visual.GoyleAppearance)
            {
                string name = GoyleHurtVoices[Random.Range(0, GoyleHurtVoices.Length)];
                PlayPlayerDuelVoice("PC_AsG_" + name, 1f);
                return;
            }
            if (playerDuelVoice) playerDuelVoice.Stop();
            string key = playerHurtSounds[Random.Range(0, playerHurtSounds.Length)];
            if (!sounds || key == null) return;
            if (!playerHurtVoice) playerHurtVoice = CreateDuelHurtVoice(harry.transform);
            sounds.PlayControlled(playerHurtVoice, key, 1f, 1f, false);
        }

        private void PlayRivalRictusempraHurt()
        {
            if (!sounds) return;
            string mesh = model.Renderer && model.Renderer.sharedMesh ? model.Renderer.sharedMesh.name : "";
            bool male = mesh.Equals("skhp2_genmale1Mesh", StringComparison.OrdinalIgnoreCase) ||
                mesh.Equals("skhp2_genmale2Mesh", StringComparison.OrdinalIgnoreCase) ||
                mesh.Equals("skDracoMesh", StringComparison.OrdinalIgnoreCase);
            if (!rivalHurtVoice)
            {
                rivalHurtVoice = CreateDuelHurtVoice(rival);
                rivalHurtVoice.maxDistance = 100000f * Unit;
            }
            string voice = $"Quidditch_sfx.Q_{(male ? "m" : "f")}seeker_ouch{Random.Range(1, 9):00}";
            sounds.PlayControlled(rivalHurtVoice, voice, 2f, 1f, false);
        }

        private static void StopRictusempraReaction(CharacterModel actor)
        {
            if (actor) actor.GetComponent<CutsceneBoneAnimation>()?.StopOwnedChannel(DefenceBone, RictusempraReaction);
        }

        private void FinishPlayerRictusempraReaction()
        {
            playerRictusempraCancelsAim = false;
            StopRictusempraReaction(visual ? visual.Model : null);
            if (charging) CancelPlayerCharge();
        }

        private void StartRivalRictusempraReaction()
        {
            if (rivalRictusempraReaction && ChannelActive(model, RictusempraReaction)) return;
            rivalRictusempraReaction = true;
            action = OpponentAction.Hit;
            moving = false;
            rivalTimer = Time.time + 2f;
            model.SetIdle("duel_idle");
            model.PlaySequence("duel_idle", true, .8f, .25f);
            if (!model.PlayBoneSequence(DefenceBone, RictusempraReaction, false, 1f, .3f, FinishRivalRictusempraReaction))
                FinishRivalRictusempraReaction();
        }

        private void FinishRivalRictusempraReaction()
        {
            if (!rivalRictusempraReaction) return;
            rivalRictusempraReaction = false;
            StopRictusempraReaction(model);
            if (Active && action == OpponentAction.Hit) StartPatrol();
        }

        private void Hit(Shot shot)
        {
            bool targetHarry=!shot.fromHarry, ric=shot.spell==25;
            float max=ric ? maxHealth : maxHealth/5f;
            float damage=(targetHarry ? .25f : .25f*intellect*intellect-.625f*intellect+.5f)*max*
                (targetHarry ? Mathf.Max(1,shot.charge) : shot.charge);
            bool damageBranch = ric || Random.Range(0, 2) == 0;
            int delta = damageBranch && shot.charge != 0f ? (int)Mathf.Clamp(damage, 1f, maxHealth * .5f) : 0;
            if (!ric)
            {
                Sound("Dueling_MIM_hit");
                string outcome = damageBranch ? "Dueling_MIM_self_damage" : "Dueling_MIM_self_lucky";
                Sound(outcome);
                Debug.Log($"Duel Mimblewimble outcome target={(targetHarry ? "Harry" : "opponent")} charge={shot.charge:F3} cue={outcome}");
            }
            if(targetHarry)
            {
                if (campaign.DebugInvulnerable) return;
                if(difficulty>(ric ? 0 : 1)) delta*=difficulty+1;
                campaign.Health=Mathf.Max(0,campaign.Health-delta);
                float stunUntil = Time.time + (ric ? 1f + intellect : 2f + 2f * intellect);
                if (!ric || playerStun < stunUntil)
                    playerStun = stunUntil;
                // The Rictusempra reaction calls StopAiming after FinishAnim.
                playerRictusempraCancelsAim = ric &&
                    (playerRictusempraCancelsAim || charging || playerCasting || playerDefending);
                CancelPlayerCharge();
                FinishPlayerDefence();
                if (ric) PlayHarryRictusempraHurt();
                if (visual && visual.Model)
                {
                    if (ric)
                    {
                        StopMimbleReaction(visual.Model);
                        if (!ChannelActive(visual.Model, RictusempraReaction))
                            visual.Model.PlayBoneSequence(DefenceBone, RictusempraReaction, false, 1f, .3f, FinishPlayerRictusempraReaction);
                    }
                    else if (!ChannelActive(visual.Model, MimbleReactionClip))
                        visual.Model.PlayBoneSequence(DefenceBone, MimbleReactionClip, false, 1f, .3f, FinishPlayerMimbleReaction);
                }
            }
            else
            {
                OpponentHealth=Mathf.Max(0,OpponentHealth-delta);
                if (ric)
                {
                    rivalMimbleReaction = false;
                    rivalMimbleStunUntil = 0f;
                    StopMimbleReaction(model);
                    PlayRivalRictusempraHurt();
                    if (OpponentHealth > 0) StartRivalRictusempraReaction();
                }
                else if (OpponentHealth > 0)
                {
                    rivalRictusempraReaction = false;
                    StopRictusempraReaction(model);
                    StartRivalMimbleReaction();
                }
            }
            Debug.Log($"Duel impact {shot.spell}: Harry={campaign.Health}, opponent={OpponentHealth}, damage={delta}");
            if(campaign.Health==0 || OpponentHealth==0) Finish(OpponentHealth==0);
            else commentary.Say(targetHarry ? DuelCommentary.Moment.OpponentHitHarry : DuelCommentary.Moment.HarryHitOpponent);
        }

        private void Finish(bool victory)
        {
            if (!Active || finishingResult) return;
            finishingResult = true;
            if (campaign.DuelOpponent > 0) campaign.FinishVendorDuel(victory);
            commentary.Say(victory ? DuelCommentary.Moment.Win : DuelCommentary.Moment.Lose);
            string result = victory ? won : lost;
            try
            {
                dispatch(result);
            }
            finally
            {
                EndDuel();
                Debug.Log($"Duel finished: {result}, campaign health restored to {savedHealth}");
            }
        }

        private void EndDuel()
        {
            Active = false;
            finishingResult = false;
            StopMimbleReaction(visual ? visual.Model : null);
            StopMimbleReaction(model);
            StopRictusempraReaction(visual ? visual.Model : null);
            StopRictusempraReaction(model);
            rivalMimbleReaction = playerRictusempraCancelsAim = rivalRictusempraReaction = false;
            CancelPlayerCharge();
            SetGlow(ref playerGlow,ref glowChoice,-1,HarryCenter,0);
            SetGlow(ref opponentGlow,ref opponentGlowChoice,-1,rival.position,0);
            playerDefending = playerShield = defenceHeld = false;
            StopDefenceAnimation(visual ? visual.Model : null);
            StopDefenceAnimation(model);
            DestroyEffect(ref playerShieldFx);
            DestroyEffect(ref rivalShieldFx);
            bolts.RemoveAll(shot => shot.spell == DefenceSpell);
            foreach (var shot in bolts) shot.afterResult = true;
            playerTrackedSpells.Clear();
            model.SetIdle("duel_idle");
            OpponentHealth = 0;
            cameraRig.SetDueling(false);
            campaign.Health = savedHealth;
        }

        public string CaptureCheckpoint()
        {
            var saved = new SavedFlights();
            foreach (var shot in bolts)
            {
                if (!shot.afterResult) continue;
                saved.shots.Add(new SavedFlight
                {
                    position = shot.position, direction = shot.direction,
                    acceleration = shot.launchAcceleration.GetValueOrDefault(),
                    hasAcceleration = shot.launchAcceleration.HasValue,
                    charge = shot.charge, speed = shot.speed, remaining = shot.remaining,
                    spell = shot.spell, fromHarry = shot.fromHarry
                });
            }
            return saved.shots.Count == 0 ? null : JsonUtility.ToJson(saved);
        }

        public void RestoreCheckpoint(string data)
        {
            var saved = JsonUtility.FromJson<SavedFlights>(data);
            if (saved?.shots == null) return;
            foreach (var flight in saved.shots)
            {
                if (flight == null || (flight.spell != 25 && flight.spell != 26) ||
                    flight.remaining < 0f || flight.direction.sqrMagnitude == 0f) continue;
                var shot = new Shot
                {
                    position = flight.position, direction = flight.direction,
                    launchAcceleration = flight.hasAcceleration ? (Vector3?)flight.acceleration : null,
                    charge = flight.charge, speed = flight.speed, remaining = flight.remaining,
                    spell = flight.spell, fromHarry = flight.fromHarry, afterResult = true
                };
                shot.effect = effects.CreateProjectile(shot.spell, shot.position, prime: false,
                    flightRotation: Quaternion.LookRotation(shot.direction), playIncantation: false);
                ScaleFlight(shot);
                bolts.Add(shot);
            }
        }

        private void OnDestroy() => effects?.Dispose();
    }
}
