using System;
using System.Collections.Generic;
using System.IO;
using Hp2.Actors;
using Hp2.Geometry;
using Hp2.Models;
using Hp2.Music;
using Hp2.Packages;
using UnityEngine;

namespace Hp2.Spells
{
    internal sealed class SpellLessonView
    {
        internal readonly string GameRoot;
        private readonly Transform root;
        private readonly UnrealPackage game;
        private readonly ActorProperties board, pose;
        private readonly CharacterModel shape;
        private readonly CharacterModel[] arrows;
        private readonly MapSoundEffects sounds;
        private readonly Texture2D[,] textures = new Texture2D[4,3];
        private readonly string[] hitSounds = new string[4];
        private readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();
        private string missSound, wandSound, awardSound;
        private Transform wand;
        private AudioSource audio;
        private Camera camera, source;
        private Vector3 initial;
        private Quaternion orientation;
        private bool initialized;

        internal SpellLessonView(Transform root, UnrealPackage map, UnrealPackage game,string shapeName,
            ActorProperties board, ActorProperties camera,List<ActorProperties> knots)
        {
            this.root=root; this.game=game; this.board=board; pose=camera;
            GameRoot=Directory.GetParent(Path.GetDirectoryName(map.Path)).FullName;
            shape=root.Find(shapeName)?.GetComponentInChildren<CharacterModel>(true);
            arrows=new CharacterModel[knots.Count];
            for (int i=0;i<knots.Count;i++)
            {
                Transform node=root.Find(knots[i].CutName);
                arrows[i]=node ? node.GetComponentInChildren<CharacterModel>(true) : null;
                if (node) node.localRotation=board.Rotation;
            }
            sounds=root.GetComponent<MapSoundEffects>();
        }

        private string Sound(PackageExport cls,string field)
        {
            if (!TaggedDefaults.TryObject(game,cls,field,out int reference) || reference>=0) return null;
            var sound=game.Imports[-reference-1];
            return game.ObjectName(sound.OuterIndex)+"."+sound.Name;
        }

        private void Prepare()
        {
            if (initialized) return;
            var models=UnrealPackage.Open(Path.Combine(GameRoot,"System","HPModels.u"));
            var catalog=new ClassModelCatalog(game,models);
            if (!catalog.TryFind("SpellLessonWand",out var mesh)) throw new InvalidDataException("SpellLessonWand mesh missing");
            wand=new GameObject("Spell lesson wand").transform;
            wand.SetParent(root,false);
            wand.localRotation=board.Rotation;
            var cls=Array.Find(game.Exports,e=>e.ClassIndex==0 && e.Name=="SpellLessonWand");
            if (TaggedDefaults.TryFloat(game,cls,"DrawScale",out float scale)) wand.localScale=Vector3.one*scale;
            CharacterModel.Create(models,mesh,wand);
            wand.gameObject.SetActive(false);
            var pack=UnrealPackage.Open(Path.Combine(GameRoot,"Textures","SpellShapes.utx"));
            var sourceTextures=new SurfaceTextures(pack);
            var pointClass=Array.Find(game.Exports,e=>e.ClassIndex==0 && e.Name=="SpellLessonInterpolationPoint");
            var triggerClass=Array.Find(game.Exports,e=>e.ClassIndex==0 && e.Name=="SpellLessonTrigger");
            string[] dir={"up","dn","lt","rt"},full={"Up","Down","Left","Right"},status={"idle","hit","miss"};
            for(int i=0;i<4;i++)
            {
                hitSounds[i]=Sound(pointClass,"soundHitArrow"+full[i]);
                for(int j=0;j<3;j++)
                {
                    string key="spar_"+dir[i]+"_"+status[j];
                    int idx=Array.FindIndex(pack.Exports,e=>e.Name.Equals(key,StringComparison.OrdinalIgnoreCase) && pack.ClassName(e)=="Texture");
                    if(idx<0) throw new InvalidDataException("Missing arrow texture "+key);
                    var image=sourceTextures.Read(idx+1,true);
                    if(image==null) throw new InvalidDataException("Unreadable arrow texture "+key);
                    var texture=new Texture2D(image.Width,image.Height,TextureFormat.RGBA32,true) { name=key };
                    texture.SetPixelData(image.Rgba,0); texture.Apply(true,true);
                    textures[i,j]=texture;
                }
            }
            missSound=Sound(pointClass,"soundMissed");
            wandSound=Sound(triggerClass,"soundWand");
            awardSound=Sound(triggerClass,"soundAddHousePts");
            audio=root.gameObject.AddComponent<AudioSource>();
            audio.playOnAwake=false;
            initialized=true;
        }

        internal void Open()
        {
            Prepare();
            foreach (var view in root.GetComponentsInChildren<Camera>())
                if (view.isActiveAndEnabled && (!source || view.depth>source.depth)) source=view;
            if (!source) throw new InvalidDataException("No camera for spell lesson");
            if(!camera)
            {
                var node=new GameObject("Spell lesson camera");
                node.transform.SetParent(root,false);
                camera=node.AddComponent<Camera>();
            }
            camera.CopyFrom(source);
            camera.enabled=true;
            camera.depth=source.depth+1;
            initial=source.transform.position;
            orientation=source.transform.rotation;
            camera.transform.SetPositionAndRotation(initial,orientation);
            source.enabled=false;
            if(shape) shape.Renderer.enabled=true;
        }

        internal void FlyTo(float t)
        {
            Vector3 target=root.TransformPoint(board.Position);
            var location=Vector3.Lerp(initial,root.TransformPoint(pose.Position),1f-(1f-t)*(1f-t));
            Vector3 toward=target-location;
            var rotation=toward.sqrMagnitude>0 ? Quaternion.LookRotation(toward) : orientation;
            camera.transform.SetPositionAndRotation(location,Quaternion.Slerp(orientation,rotation,t));
        }

        internal void ShowWand(Vector3 position)
        {
            if(!wand.gameObject.activeSelf) wand.gameObject.SetActive(true);
            wand.localPosition=position;
        }

        internal void HideWand() => wand.gameObject.SetActive(false);
        internal void StartWandSound()
        {
            if (sounds && wandSound!=null) sounds.SetAmbientSound(wand,"HPSounds."+wandSound);
        }

        internal void StopWandSound()
        {
            foreach(var source in wand.GetComponents<AudioSource>()) if(source.loop) source.Stop();
        }

        internal void SetArrow(int index,byte arrow,int state)
        {
            var model=arrows[index];
            if(!model) return;
            model.Renderer.enabled=arrow<4;
            if(arrow>=4) return;
            model.Renderer.GetPropertyBlock(properties);
            properties.SetTexture("_MainTex",textures[arrow,state]);
            model.Renderer.SetPropertyBlock(properties);
        }

        internal void PlayAwardSound()
        {
            if (sounds && awardSound!=null) sounds.PlayAt(audio,awardSound);
        }

        internal void PlayArrowSound(byte arrow,bool success)
        {
            var key=success ? hitSounds[arrow] : missSound;
            if (sounds && key!=null) sounds.PlayAt(audio,key);
        }

        internal void Close()
        {
            if(shape) shape.Renderer.enabled=false;
            foreach(var model in arrows) if(model) model.Renderer.enabled=false;
            if(wand) wand.gameObject.SetActive(false);
            if(camera) camera.enabled=false;
            if(source) source.enabled=true;
            source=null;
        }

        internal void Dispose()
        {
            foreach(var texture in textures) if(texture) UnityEngine.Object.Destroy(texture);
        }
    }
}
