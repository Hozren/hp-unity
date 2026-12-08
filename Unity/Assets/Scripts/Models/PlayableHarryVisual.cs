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
        private bool gameplay, weaponVisible = true;
        private Motion? current;
        private float drinkingUntil;
        private float timeInAir;
        private bool groundedLast, landing, airborne;

        public CharacterModel Model => model;
        internal bool GoyleAppearance { get; private set; }
        public string ActiveMotion => current.HasValue ? names[(int)current.Value] : null;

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
            model.EnableActorShadow = true;
            authored=cutsceneHarry;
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
        public void ResumeAfterMount()
        {
            current = null;
            airborne = landing = false;
            groundedLast = true;
            timeInAir = 0f;
            Select(Motion.Idle, true, .8f, .1f);
        }

        public void Move(Vector2 localInput, bool grounded, bool jumped, bool runningJump,
            bool ectoplasmJump, float delta)
        {
            if(!model) return;
            model.SetSurfaceContact(grounded && !jumped);
            if (Time.time < drinkingUntil) return;
            if (ectoplasmJump)
            {
                Select(Motion.Jump, false, 1f, .1f);
                return;
            }
            if (grounded && inEctoplasm && current == Motion.Jump && model.ActiveOneShot != null &&
                model.IsPlayingSequence(names[(int)Motion.Jump])) return;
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
                else if(localInput.normalized.y>=.75f) Select(Motion.Run,true,.9f,0);
                else if(localInput.normalized.y<-.75f) Select(Motion.WalkBack,true,.9f,0);
                else Select(localInput.x>0 ? Motion.StrafeRight : Motion.StrafeLeft,true,.9f,0);
            }
            groundedLast=grounded;
        }

        internal void DrinkPotion()
        {
            if (!model || !model.PlaySequence("DrinkPotion", false, 1, .1f)) return;
            current = null;
            drinkingUntil = Time.time + model.SequenceDuration("DrinkPotion");
        }

        internal void Spongify()
        {
            if (!model) return;
            current = null;
            airborne = true;
            landing = false;
            model.SetSurfaceContact(false);
            model.PlaySequence("spongify", true, 1, .1f);
        }

        private void Select(Motion motion,bool loop,float rate,float tween)
        {
            if(current==motion) return;
            Action complete=motion==Motion.Land ? (Action)(()=>landing=false) : null;
            if(model.PlaySequence(names[(int)motion],loop,rate,tween,complete)) current=motion;
        }
    }
}

