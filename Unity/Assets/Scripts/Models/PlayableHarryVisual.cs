using System;
using System.IO;
using Hp2.Packages;
using UnityEngine;

namespace Hp2.Models
{
    public sealed class PlayableHarryVisual : MonoBehaviour, Hp2.Player.IMapCheckpoint
    {
        // cHarryAnims field order in the game package.
        private enum Motion { Idle, Walk, Run, WalkBack, StrafeRight, StrafeLeft, Jump, Jump2, Fall, Land }
        private string[] names, mainNames, ectoplasmNames, duelNames;
        private bool dueling, inEctoplasm;
        private CharacterModel model, authored;
        private Transform wandSocket;
        private UnrealPackage meshSource;
        private CharacterModel goyleSkin;
        private CharacterModel playerWand, sceneWand;
        private CharacterModel playerSword, sceneSword;
        private string[] swordNames;
        private bool usingSword;
        public bool UsingSword => usingSword;
        public Vector3 SwordTip(float length) => wandSocket.position - wandSocket.up * length;
        internal Vector3 SwordForward => wandSocket.forward;
        private bool gameplay, weaponVisible = true;
        private static readonly string[] GoyleHurtEmotes =
        {
            "Adv7aSlyth_26", "Adv7aSlyth_26a", "Adv7aSlyth_26b", "Emote_13", "Emote_13a", "Emote_13b",
            "Adv7aSlyth_25", "Adv7aSlyth_25a", "Adv7aSlyth_25b", "Adv7aSlyth_25c", "Emote_14", "Emote_14a", "Emote_14b",
            "Emote_15", "Emote_15a", "Emote_15b", "Adv7aSlyth_27", "Adv7aSlyth_27a", "Adv7aSlyth_27b",
            "Adv7aSlyth_28", "Adv7aSlyth_28a", "Adv7aSlyth_28b", "Emote_16", "Emote_16a", "Emote_16b", "Emote_17"
        };
        private Motion? current;
        private int ectoplasmJumpPlayback = -1;
        private const string PotionAnimationBone = "bip01 Spine1";
        private const string PotionAnimation = "DrinkPotion";
        private CharacterModel potionBottle;
        private float timeInAir;
        private bool groundedLast, landing, airborne;
        private bool celebrating;
        private float postMountLocomotionTween;
        internal const float MountSettleTween = .1f;

        public CharacterModel Model => model;
        internal float IdleRootOffset { get; private set; }
        internal bool GoyleAppearance { get; private set; }
        internal bool DrinkingPotion => model && model.GetComponent<Hp2.Models.CutsceneBoneAnimation>() is { } channels &&
            channels.HasOwnedChannel(PotionAnimationBone, PotionAnimation);
        public string ActiveMotion => current.HasValue ? names[(int)current.Value] : null;
        internal bool Celebrating => celebrating;
        internal bool GroundedWandIdle => gameplay && !usingSword && !dueling && groundedLast &&
            current == Motion.Idle && model && model.isActiveAndEnabled && model.IsLoopingSequence(names[(int)Motion.Idle]);

        public void Initialize(UnrealPackage game, UnrealPackage meshPackage, PackageExport mesh, Transform actor,
            float cylinderHeight, CharacterModel cutsceneHarry)
        {
            var playerClass=Array.Find(game.Exports,e=>e.ClassIndex==0 && e.Name.Equals("harry",StringComparison.OrdinalIgnoreCase));
            meshSource = meshPackage;
            mainNames = ReadMotionSet(game, playerClass, 0);
            ectoplasmNames = ReadMotionSet(game, playerClass, 1);
            duelNames = ReadMotionSet(game, playerClass, 5);
            swordNames = ReadMotionSet(game, playerClass, 3);
            names = mainNames;
            var feet=new GameObject("Harry feet").transform;
            feet.SetParent(actor,false);
            model=CharacterModel.Create(meshPackage,mesh,feet);
            model.SetPlacement(true,cylinderHeight*.5f,Vector3.zero,true);
            model.SmoothSteps = true;
            model.EnableActorShadow = true;
            authored=cutsceneHarry;
            model.WearStudio();
            if (authored) authored.WearStudio();
            var wand = Array.Find(meshPackage.Exports, e => e.Name.Equals("WandMesh", StringComparison.OrdinalIgnoreCase)
                && meshPackage.ClassName(e) == "SkeletalMesh");
            if (wand != null)
            {
                wandSocket = FindWeaponSocket(model);
                if (wandSocket) playerWand = CharacterModel.Create(meshPackage, wand, wandSocket);
                var authoredSocket = FindWeaponSocket(authored);
                if (authoredSocket) sceneWand = CharacterModel.Create(meshPackage, wand, authoredSocket);
            }
            SetGameplay(true);
            Select(Motion.Idle,true,.8f,0);
            // Ledge heights are measured from the capsule base. The rendered
            // sole also includes the model's bottom alignment allowance.
            IdleRootOffset = model.Bones[0].position.y - feet.position.y +
                model.StandingHeight - cylinderHeight * .5f;
        }

        internal void SetGoyle(bool goyle)
        {
            if (goyle && !goyleSkin)
            {
                var mesh = Array.Find(meshSource.Exports, item => item.Name.Equals("skGoyleMesh", StringComparison.OrdinalIgnoreCase)
                    && meshSource.ClassName(item) == "SkeletalMesh");
                if (mesh == null) throw new InvalidDataException("Missing skGoyleMesh in HPModels.u");
                goyleSkin = CharacterModel.Create(meshSource, mesh, transform);
                goyleSkin.gameObject.SetActive(false);
            }
            model.SetHarrySkin(goyle ? goyleSkin : null);
            if (authored) authored.SetHarrySkin(goyle ? goyleSkin : null);
            GoyleAppearance = goyle;
        }

        private static string[] ReadMotionSet(UnrealPackage game, PackageExport playerClass, int index)
        {
            if (!TaggedDefaults.TryStruct(game, playerClass, "HarryAnims", "cHarryAnims", index, out var bytes))
                throw new InvalidDataException("Missing Harry animation set " + index);
            var sequences = new string[10];
            using (var reader = new BinaryReader(new MemoryStream(bytes, false)))
            {
                for (int i = 0; i < sequences.Length; i++)
                    sequences[i] = game.Names[UnrealPackage.Compact(reader)];
                if (reader.BaseStream.Position != reader.BaseStream.Length)
                    throw new InvalidDataException("Invalid Harry animation set " + index);
            }
            return sequences;
        }

        internal static string PickHurtEmote(bool goyle)
        {
            if (goyle) return "Har_Emotes.PC_AsG_" + GoyleHurtEmotes[UnityEngine.Random.Range(0, GoyleHurtEmotes.Length)];
            int slot = UnityEngine.Random.Range(0, 15);
            return slot < 13 ? "Har_Emotes.ouch" + (slot + 1) : "Har_Emotes.oof" + (slot - 12);
        }

        internal bool InEctoplasm => inEctoplasm;
        // Contact can end before stateEctoJump's one-shot finishes.
        internal bool EctoplasmJumpActive => model && model.PlaybackVersion == ectoplasmJumpPlayback &&
            model.ActiveOneShot != null;

        internal void SetEctoplasm(bool active)
        {
            inEctoplasm = active;
            SelectMotionSet();
        }

        internal void SetDueling(bool active)
        {
            dueling = active;
            SelectMotionSet();
        }

        private void SelectMotionSet()
        {
            var target = usingSword ? swordNames : dueling ? duelNames : inEctoplasm ? ectoplasmNames : mainNames;
            if (names == target) return;
            names = target;
            current = null;
            landing = false;
        }

        public void SetGameplay(bool gameplay)
        {
            this.gameplay = gameplay;
            SetWeaponVisible(weaponVisible);
            if(model) model.Renderer.enabled=gameplay;
            if(authored) authored.Renderer.enabled=!gameplay;
            if (potionBottle) potionBottle.Renderer.enabled = gameplay;
        }

        internal static Transform FindWeaponSocket(CharacterModel character)
        {
            return character ? Array.Find(character.Bones, b =>
                b.name.Equals("WeaponRight", StringComparison.OrdinalIgnoreCase)) : null;
        }

        public void SetWeaponVisible(bool visible)
        {
            weaponVisible = visible;
            if (playerWand) playerWand.Renderer.enabled = visible && gameplay && !usingSword;
            if (sceneWand) sceneWand.Renderer.enabled = visible && !gameplay && !usingSword;
            if (playerSword) playerSword.Renderer.enabled = visible && gameplay && usingSword;
            if (sceneSword) sceneSword.Renderer.enabled = visible && !gameplay && usingSword;
        }

        public string CaptureCheckpoint() => usingSword ? "sword" : "wand";

        public void RestoreCheckpoint(string data)
        {
            if ((data == "sword" && !usingSword) || (data == "wand" && usingSword))
                ToggleSword();
        }

        public bool ToggleSword()
        {
            if (!playerSword)
            {
                var sword = Array.Find(meshSource.Exports, e => e.Name.Equals("skGryf_SwordMesh", StringComparison.OrdinalIgnoreCase)
                    && meshSource.ClassName(e) == "SkeletalMesh");
                if (sword == null || !wandSocket) return false;
                playerSword = CharacterModel.Create(meshSource, sword, wandSocket);
                var sceneSocket = FindWeaponSocket(authored);
                if (sceneSocket) sceneSword = CharacterModel.Create(meshSource, sword, sceneSocket);
            }
            usingSword = !usingSword;
            SetWeaponVisible(weaponVisible);
            SelectMotionSet();
            return true;
        }

        public bool TryWandTip(out Vector3 tip)
        {
            // BaseWand.GetWandEndPoint offsets WeaponLoc by -20 UU on local Unreal Z.
            tip = wandSocket ? wandSocket.position - wandSocket.up * (.0254f * 20f) : Vector3.zero;
            return gameplay && weaponVisible && wandSocket;
        }

        internal bool TryWandLaunchSocket(out Vector3 origin, out Vector3 spawn)
        {
            origin = wandSocket ? wandSocket.position : Vector3.zero;
            spawn = wandSocket ? origin + wandSocket.up * (.0254f * 20f) : origin;
            return gameplay && weaponVisible && wandSocket;
        }

        internal bool TryLumosWandTip(out Vector3 tip) => TryCutsceneWandTip(out tip) && !usingSword;

        internal Transform CutsceneCasterTransform => gameplay || !authored ? transform : authored.transform.parent;

        internal bool TryCutsceneWandTip(out Vector3 tip)
        {
            var socket = gameplay ? wandSocket : FindWeaponSocket(authored);
            if (!socket) socket = wandSocket;
            tip = socket ? socket.position - socket.up * (.0254f * 20f) : Vector3.zero;
            return socket;
        }

        public void ResumeAfterMount()
        {
            current = null;
            airborne = landing = false;
            groundedLast = true;
            timeInAir = 0f;
            postMountLocomotionTween = MountSettleTween;
            Select(Motion.Idle, true, .8f, MountSettleTween);
        }

        public void Move(Vector2 localInput, bool grounded, bool jumped, bool runningJump,
            bool ectoplasmJump, float delta)
        {
            if(!model) return;
            if (celebrating) return;
            float locomotionTween = postMountLocomotionTween;
            postMountLocomotionTween = 0f;
            model.SetSurfaceContact(grounded && !jumped);
            if (EctoplasmJumpActive) return;
            if (ectoplasmJump)
            {
                if (model.PlaySequence(names[(int)Motion.Jump], false, 1f, .1f))
                {
                    current = Motion.Jump;
                    ectoplasmJumpPlayback = model.PlaybackVersion;
                }
                return;
            }
            if(jumped)
            {
                airborne=true; landing=false;
                timeInAir = delta;
                Select(runningJump ? Motion.Jump2 : Motion.Jump, false, 1f, .1f);
            }
            else if(!grounded)
            {
                airborne|=groundedLast;
                timeInAir += delta;
                if(timeInAir > .35f) Select(Motion.Fall,true,1f,.4f);
            }
            else if(airborne)
            {
                airborne=false; landing=true;
                timeInAir = 0f;
                Select(Motion.Land,false,1f,.1f);
            }
            else if(!landing || localInput.sqrMagnitude>0.001f)
            {
                landing=false;
                if(localInput.sqrMagnitude<.001f) Select(Motion.Idle,true,.8f,.25f);
                else if(localInput.normalized.y>=.75f) Select(Motion.Run,true,.9f,locomotionTween);
                else if(localInput.normalized.y<-.75f) Select(Motion.WalkBack,true,.9f,locomotionTween);
                else Select(localInput.x>0 ? Motion.StrafeRight : Motion.StrafeLeft,true,.9f,locomotionTween);
            }
            groundedLast=grounded;
        }

        internal Hp2.Models.CutsceneBoneAnimation.SavedChannel CapturePotionAnimation() =>
            model ? model.GetComponent<Hp2.Models.CutsceneBoneAnimation>()?.CaptureOwnedChannel(
                PotionAnimationBone, PotionAnimation) : null;

        internal bool DrinkPotion(Action complete, Hp2.Models.CutsceneBoneAnimation.SavedChannel saved = null)
        {
            if (!model || !(saved == null
                ? model.PlayBoneSequence(PotionAnimationBone, PotionAnimation, false, 1f, .4f, complete)
                : model.RestoreOwnedBoneSequence(saved, complete))) return false;
            if (!DrinkingPotion) return true;
            if (!potionBottle)
            {
                var forearm = Array.Find(model.Bones, bone =>
                    bone.name.Equals("bip01 L Forearm", StringComparison.OrdinalIgnoreCase));
                var bottle = Array.Find(meshSource.Exports, item =>
                    item.Name.Equals("skharry_bottleMesh", StringComparison.OrdinalIgnoreCase) &&
                    meshSource.ClassName(item) == "SkeletalMesh");
                if (forearm && bottle != null) potionBottle = CharacterModel.Create(meshSource, bottle, forearm);
            }
            if (potionBottle)
            {
                potionBottle.Renderer.enabled = gameplay;
                potionBottle.gameObject.SetActive(true);
            }
            return true;
        }

        internal void EndPotionAnimation()
        {
            if (model) model.GetComponent<Hp2.Models.CutsceneBoneAnimation>()?.StopOwnedChannel(
                PotionAnimationBone, PotionAnimation);
            if (potionBottle) potionBottle.gameObject.SetActive(false);
        }

        internal void Spongify()
        {
            if (!model) return;
            current = null;
            airborne = true;
            landing = false;
            model.SetSurfaceContact(false);
            model.PlaySequence("spongify", true, 1, .4f);
        }

        // harry.CelebrateCardSet: PlayAnim('celebrate',1.0,0.2) in the
        // CelebrateCardSet state, which replaces PlayerWalking until the camera
        // leaves CM_CutScene.
        internal bool Celebrate(Action complete)
        {
            if (!model || celebrating) return false;
            if (!model.PlaySequence("celebrate", false, 1f, .2f, () =>
                {
                    celebrating = false;
                    current = null;
                    complete?.Invoke();
                })) return false;
            celebrating = true;
            current = null;
            return true;
        }

        private void Select(Motion motion,bool loop,float rate,float tween)
        {
            if(current==motion) return;
            Action complete=motion==Motion.Land ? (Action)(()=>landing=false) : null;
            if(model.PlaySequence(names[(int)motion],loop,rate,tween,complete)) current=motion;
        }
    }
}
