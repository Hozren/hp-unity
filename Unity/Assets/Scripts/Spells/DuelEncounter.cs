using System;
using System.Collections.Generic;
using System.IO;
using Hp2.Actors;
using Hp2.Cutscenes;
using Hp2.Dialogue;
using Hp2.Models;
using Hp2.Packages;
using Hp2.Preview;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Hp2.Spells
{
    internal sealed class DuelEncounter : MonoBehaviour
    {
        private const float Unit = .0254f;
        private int maxHealth;
        private enum OpponentAction { Patrol, Cast, Reflect, Hit }
        private sealed class Shot
        {
            public Vector3 position, direction;
            public float charge, speed, remaining;
            public byte spell;
            public bool fromHarry;
            public Transform effect;
        }

        public bool Active { get; private set; }
        public int OpponentHealth { get; private set; }
        public int SelectedSpell { get; private set; }
        public float Charge => charging && SelectedSpell != 2 ? Mathf.Clamp01((Time.time - chargeStarted) / chargeTime) : 0;

        private CharacterController harry;
        private CharacterModel model;
        private Transform rival;
        private StandardFollowCamera cameraRig;
        private PlayableHarryVisual visual;
        private SpellVisuals effects;
        private DuelCommentary commentary;
        private Hp2.Music.MapSoundEffects sounds;
        private AudioSource soundSource;
        private MeshCollider world;
        private CampaignState campaign;
        private Func<string,bool> dispatch;
        private string won, lost, gameData;
        private int difficulty, savedHealth;
        private readonly List<Shot> bolts = new List<Shot>();
        private readonly float[] speeds = new float[2];
        private float chargeTime, intellect, radius, height, groundSpeed, lifetime, reach, autoHitDistance;
        private Transform playerShieldFx, rivalShieldFx, playerGlow, opponentGlow, rivalWand;
        private int glowChoice=-1, opponentGlowChoice=-1;
        private float minChargeScale,maxChargeScale;
        private float chargeStarted, rivalStarted, rivalTimer, rivalShield, playerShield, playerStun;
        private float castLength, nextDecision, forwardLimit;
        private Vector3 rivalStart, playerStart, destination;
        private int rivalSpell;
        private bool released, charging, moving;
        private OpponentAction action;

        internal static void Install(UnrealPackage map, Transform root, CampaignState campaign, Func<string,bool> dispatch)
        {
            foreach (var actor in LevelActors.InLevel(map))
            {
                if (map.ClassName(actor) != "Duellist") continue;
                var data = new MapLightSettings(map).Read(actor);
                var node = root.gameObject.AddComponent<DuelEncounter>();
                node.campaign = campaign;
                node.dispatch = dispatch;
                node.harry = root.GetComponentInChildren<CharacterController>(true);
                node.visual = node.harry.GetComponent<PlayableHarryVisual>();
                node.sounds = root.GetComponent<Hp2.Music.MapSoundEffects>();
                node.soundSource = root.gameObject.AddComponent<AudioSource>();
                node.soundSource.playOnAwake=false;
                node.world = root.Find("Map geometry").GetComponent<MeshCollider>();
                node.effects = new SpellVisuals(map,root);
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
                node.forwardLimit = Read("Duellist","fLimitInXDirection") * Unit;
                node.difficulty = SpellLesson.ReadDifficulty(Path.Combine(system,"DefUser.ini"));
                DuelHud.Install(node.gameObject,map.Path,() => node.Active,() => node.SelectedSpell,() => node.OpponentHealth*100f/node.maxHealth);
                return;
            }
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
            playerStun = playerShield = rivalShield = 0;
            charging = moving = false;
            StartPatrol();
            commentary.Say(DuelCommentary.Moment.Intro);
            nextDecision = Time.time + model.SequenceDuration("duel_idle");
            Debug.Log($"Duel started: intellect={intellect}, charge={chargeTime}, speeds={speeds[0]}/{speeds[1]}, saved health={savedHealth}, Harry={playerStart}, opponent={rivalStart}");
        }

        private void StartPatrol()
        {
            action = OpponentAction.Patrol;
            rivalSpell = playerStun > Time.time ? 0 : Random.Range(0,2);
            rivalStarted = Time.time;
            rivalTimer = 0;
            model.SetIdle("duel_idle");
            model.PlaySequence("duel_charge",true,1,.3f);
        }

        internal void ApplyInput(bool press,bool release)
        {
            if (!Active) return;
            if (!PlayerSpellEnabled(SelectedSpell))
            {
                CancelPlayerCharge();
                return;
            }
            if (press && Time.time >= playerStun)
            {
                if(SelectedSpell!=2) Sound(SelectedSpell==1 ? "Dueling_MIM_buildup" : "spell_aim");
                chargeStarted = Time.time;
                charging = true;
                if (visual && visual.Model) visual.Model.PlaySequence("duel_charge",true,1,.3f);
            }
            if (!release || !charging) return;
            float charge = Charge;
            charging = false;
            if (Time.time < playerStun) return;
            if (SelectedSpell==2)
            {
                Sound("Dueling_EXP_swoosh");
                playerShield=Time.time+ShieldDuration(visual ? visual.Model : null);
                if (playerShieldFx) effects.Finish(playerShieldFx,27,playerShieldFx.position,false);
                playerShieldFx=effects.WandEffect(27,HarryCenter,true);
                Incantation(9);
            }
            else
            {
                if (visual && visual.Model) visual.Model.PlaySequence("duel_cast",false,1,.3f);
                Shoot(true, SelectedSpell, charge);
                Incantation(SelectedSpell==0 ? 6 : 8);
            }
        }

        private void Sound(string name) { if(sounds) sounds.PlayAt(soundSource,"Magic_sfx."+name); }

        private void Incantation(int id)
        {
            DialoguePlayback.GetOrCreate(gameObject,gameData).TryStart("PC_Hry_SpellCast_0"+id+(char)('a'+Random.Range(0,3)),out _);
        }

        private static float ShieldDuration(CharacterModel actor)
        {
            if (!actor) return 0;
            actor.PlaySequence("cast_Expelliarmus",false,1,.3f);
            return actor.SequenceDuration("cast_Expelliarmus");
        }

        internal void SelectSpell(int index)
        {
            if (!Active || Charge>0 || (uint)index>=3 || index==SelectedSpell || !PlayerSpellEnabled(index)) return;
            SelectedSpell=index;
            Sound(index==0 ? "Dueling_switch2RIC" : index==1 ? "Dueling_switch2MIM" : "Dueling_switch2EXP");
        }

        internal void CancelPlayerCharge() => charging = false;
        private bool PlayerSpellEnabled(int index) => campaign.CanPlayerCast((byte)(25 + index), true);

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

        internal int PlayerMaxHealth => maxHealth;
        internal void DebugLose() => Finish(false);

        private void Update()
        {
            if (!Active || Hp2.Player.CampaignPauseMenu.BlocksGameplayInput) return;
            if (!PlayerSpellEnabled(SelectedSpell) || Input.GetMouseButtonUp(1) || Input.GetKeyUp(KeyCode.Space))
                CyclePlayerSpell();
            if (Input.GetKeyDown(KeyCode.Alpha1)) SelectSpell(0);
            if (Input.GetKeyDown(KeyCode.Alpha2)) SelectSpell(1);
            if (Input.GetKeyDown(KeyCode.Alpha3)) SelectSpell(2);
            Vector3 hand = visual && visual.TryWandTip(out var wandTip) ? wandTip : HarryCenter;
            Vector3 rivalHand = rivalWand ? rivalWand.position-rivalWand.up*(20f*Unit) : rival.position+rival.forward*radius;
            SetGlow(ref playerGlow,ref glowChoice,PlayerSpellEnabled(SelectedSpell) ? SelectedSpell : -1,hand,Charge);
            SetGlow(ref opponentGlow,ref opponentGlowChoice,action==OpponentAction.Hit || action==OpponentAction.Reflect ? -1 : rivalSpell,
                rivalHand,Mathf.Clamp01((Time.time-rivalStarted)/chargeTime));
            if (playerShieldFx)
            {
                if (Time.time>=playerShield) { effects.Finish(playerShieldFx,27,playerShieldFx.position,false); playerShieldFx=null; }
                else if (visual && visual.TryWandTip(out var tip)) playerShieldFx.position=tip;
            }
            if (rivalShieldFx)
            {
                if (Time.time>=rivalShield) { effects.Finish(rivalShieldFx,27,rivalShieldFx.position,false); rivalShieldFx=null; }
                else rivalShieldFx.position=rival.position+rival.forward*radius;
            }
            AdvanceOpponent();
            for (int i=bolts.Count-1;Active && i>=0;i--) AdvanceShot(i);
        }

        private void SetGlow(ref Transform effect, ref int previous, int choice, Vector3 at, float charge)
        {
            if(previous!=choice)
            {
                if(effect) effects.Finish(effect,(byte)(25+previous),effect.position,false);
                effect=choice>=0 ? effects.WandEffect((byte)(25+choice),at) : null;
                previous=choice;
            }
            if(!effect) return;
            effect.position=at;
            effect.localScale=Vector3.one*Mathf.Lerp(minChargeScale,maxChargeScale,charge);
        }

        private void AdvanceOpponent()
        {
            float now=Time.time;
            if (action==OpponentAction.Hit || action==OpponentAction.Reflect)
            {
                if (now >= rivalTimer) StartPatrol();
                return;
            }
            if (action==OpponentAction.Cast)
            {
                if (!released && now >= rivalTimer + castLength*20f/33f)
                {
                    released=true;
                    Shoot(false,rivalSpell,Mathf.Clamp01((now-rivalStarted)/chargeTime));
                }
                if (Active && action==OpponentAction.Cast && now>=rivalTimer+castLength) StartPatrol();
                return;
            }
            foreach (var bolt in bolts)
            {
                if (!bolt.fromHarry || Mathf.Abs(bolt.direction.z)<.0001f) continue;
                var delta=rival.position-bolt.position;
                float t=delta.z/bolt.direction.z;
                if(t<0 || Mathf.Abs(bolt.direction.x*t-delta.x)>radius*(1f+.5f*intellect)) continue;
                if(rivalSpell!=2){rivalSpell=2;rivalStarted=now;}
                if(now-rivalStarted > chargeTime*.2f*(1-intellect) && delta.magnitude<radius*(2+3*intellect))
                {
                    Sound("Dueling_EXP_swoosh");
                    rivalTimer = rivalShield = now+ShieldDuration(model);
                    if (rivalShieldFx) effects.Finish(rivalShieldFx,27,rivalShieldFx.position,false);
                    rivalShieldFx=effects.WandEffect(27,rival.position,true);
                    action=OpponentAction.Reflect;
                    return;
                }
            }
            if (rivalSpell==2 && now-rivalStarted>=chargeTime) StartPatrol();
            if (now<nextDecision) return;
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
            float charge=Mathf.Clamp01((now-rivalStarted)/chargeTime);
            if (rivalSpell!=2 && charge>.25f*(2-intellect) &&
                !world.Raycast(new Ray(position,(player-position).normalized),out _,Vector3.Distance(position,player)))
            {
                action=OpponentAction.Cast;
                model.PlaySequence("Cast",false,1,.3f);
                castLength=model.SequenceDuration("Cast");
                rivalTimer=now; released=false;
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

        private Vector3 HarryCenter => harry.transform.TransformPoint(harry.center);

        private void Shoot(bool fromHarry,int spell,float charge)
        {
            Vector3 start, target;
            if (fromHarry)
            {
                if (!visual || !visual.TryWandTip(out start)) start=HarryCenter;
                target=HarryCenter+harry.transform.forward*reach;
                // SpellCursor narrows to an opponent already on Harry's line of sight.
                if(ActorCollision.IntersectsCylinder(new Ray(HarryCenter,harry.transform.forward),rival.position,radius,height,reach,out _))
                    target=rival.position;
            }
            else
            {
                start=rival.position+Vector3.up*(height*.3f);
                target=new Vector3(start.x,HarryCenter.y,HarryCenter.z);
            }
            var shot=new Shot { fromHarry=fromHarry, spell=(byte)(25+spell), charge=charge,
                speed=speeds[spell]*(fromHarry ? 1 : difficulty==2 ? 2.5f : difficulty==1 ? 1.8f : 1f),
                position=start, direction=(target-start).normalized, remaining=lifetime };
            shot.effect=effects.CreateProjectile(shot.spell,start);
            Debug.Log($"Duel shot {(fromHarry ? "Harry" : "opponent")} {shot.spell} charge={charge:F2}");
            bolts.Add(shot);
            if (Vector3.Distance(start,fromHarry ? rival.position : HarryCenter)<autoHitDistance)
            {
                // baseWand.CastSpell calls ProcessTouch immediately inside fAutoHitDistance.
                shot.position=fromHarry ? rival.position : HarryCenter;
                AdvanceShot(bolts.Count-1);
            }

        }

        private void AdvanceShot(int index)
        {
            var shot=bolts[index];
            Vector3 center=shot.fromHarry ? rival.position : HarryCenter;
            var ray=new Ray(shot.position,shot.direction);
            float distance=shot.speed*Time.deltaTime;
            bool wall=world.Raycast(ray,out var obstruction,distance);
            if (wall) distance=obstruction.distance;
            bool contact=ActorCollision.IntersectsCylinder(ray,center,shot.fromHarry ? radius : harry.radius,
                shot.fromHarry ? height : harry.height*.5f,distance,out var enter);
            shot.position=ray.GetPoint(contact ? enter : distance);
            if(shot.effect) shot.effect.position=shot.position;
            shot.remaining-=Time.deltaTime;
            if(contact && Time.time<(shot.fromHarry ? rivalShield : playerShield))
            {
                shot.fromHarry=!shot.fromHarry;
                shot.direction=((shot.fromHarry ? rival.position : HarryCenter)-shot.position).normalized;
                shot.charge=Mathf.Min(5,shot.charge+(5-shot.charge)*.1f);
                shot.speed=Mathf.Min(1000*Unit,shot.speed+(1000*Unit-shot.speed)*.25f);
                shot.remaining=lifetime;
                Sound("Dueling_EXP_smack");
                Debug.Log("Duel spell reflected");
                return;
            }
            if (!contact && !wall && shot.remaining>0) return;
            bolts.RemoveAt(index);
            effects.Finish(shot.effect,shot.spell,shot.position,contact||wall);
            if(contact) Hit(shot);
        }

        private void Hit(Shot shot)
        {
            bool targetHarry=!shot.fromHarry, ric=shot.spell==25;
            float max=ric ? maxHealth : maxHealth/5f;
            float damage=(targetHarry ? .25f : .25f*intellect*intellect-.625f*intellect+.5f)*max*
                (targetHarry ? Mathf.Max(1,shot.charge) : shot.charge);
            int delta=shot.charge==0 || (!ric && Random.Range(0,2)!=0) ? 0 : (int)Mathf.Clamp(damage,1,maxHealth*.5f);
            if(!ric)
            {
                Sound("Dueling_MIM_hit");
                Sound(delta>0 ? "Dueling_MIM_self_damage" : "Dueling_MIM_self_lucky");
            }
            if(targetHarry)
            {
                if (campaign.DebugInvulnerable) return;
                if(difficulty>(ric ? 0 : 1)) delta*=difficulty+1;
                campaign.Health=Mathf.Max(0,campaign.Health-delta);
                playerStun=Time.time+(ric ? 1+intellect : 2+2*intellect);
                charging=false;
                if(visual && visual.Model) visual.Model.PlaySequence(ric ? "react_rictusempra" : "mimblewimble");
            }
            else
            {
                OpponentHealth=Mathf.Max(0,OpponentHealth-delta);
                rivalTimer=Time.time+(ric ? 1 : 4-2*intellect);
                action=OpponentAction.Hit; moving=false;
                model.PlaySequence(ric ? "react_rictusempra" : "mimblewimble");
            }
            Debug.Log($"Duel impact {shot.spell}: Harry={campaign.Health}, opponent={OpponentHealth}, damage={delta}");
            if(campaign.Health==0 || OpponentHealth==0) Finish(OpponentHealth==0);
            else commentary.Say(targetHarry ? DuelCommentary.Moment.OpponentHitHarry : DuelCommentary.Moment.HarryHitOpponent);
        }

        private void Finish(bool victory)
        {
            Active=false;
            charging=false;
            SetGlow(ref playerGlow,ref glowChoice,-1,HarryCenter,0);
            SetGlow(ref opponentGlow,ref opponentGlowChoice,-1,rival.position,0);
            if (playerShieldFx) effects.Finish(playerShieldFx,27,playerShieldFx.position,false);
            if (rivalShieldFx) effects.Finish(rivalShieldFx,27,rivalShieldFx.position,false);
            foreach(var shot in bolts) effects.Finish(shot.effect,shot.spell,shot.position,false);
            bolts.Clear();
            model.SetIdle("duel_idle");
            commentary.Say(victory ? DuelCommentary.Moment.Win : DuelCommentary.Moment.Lose);
            cameraRig.SetDueling(false);
            campaign.Health=savedHealth;
            if (campaign.DuelOpponent > 0) campaign.FinishVendorDuel(victory);
            string result=victory ? won : lost;
            Debug.Log($"Duel finished: {result}, campaign health restored to {savedHealth}");
            dispatch(result);
        }

        private void OnDestroy() => effects?.Dispose();
    }
}
