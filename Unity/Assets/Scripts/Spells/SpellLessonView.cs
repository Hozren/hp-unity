using System;
using System.Collections.Generic;
using System.IO;
using Hp2.Actors;
using Hp2.Geometry;
using Hp2.Dialogue;
using Hp2.Preview;
using Hp2.Models;
using Hp2.Music;
using Hp2.Packages;
using UnityEngine;

namespace Hp2.Spells
{
    internal sealed class SpellLessonView
    {
        internal readonly string GameRoot;
        internal string ProfessorName => professor ? professor.transform.parent.name : "None";
        private readonly Transform root;
        private readonly UnrealPackage game;
        private readonly ActorProperties board, pose;
        private readonly CharacterModel shape;
        private readonly CharacterModel[] arrows;
        private readonly MapSoundEffects sounds;
        private readonly MapParticleEffects particles;
        private readonly List<CharacterModel> professors = new List<CharacterModel>();
        private readonly Texture2D[,] textures = new Texture2D[4,3];
        private readonly string[] hitSounds = new string[4];
        private readonly MaterialPropertyBlock properties = new MaterialPropertyBlock();
        private string missSound, wandSound, awardSound, wandParticle;
        private const float MissRadius = 1600f * .0254f;
        private CharacterModel professor;
        private DialoguePlayback dialogue;
        private AudioSource line;
        private uint captionVersion;
        private Action<float> mouthPose, mouthRest, browRest;
        private byte[] mouthAmplitude;
        private int maxAmplitude;
        private float mouthDuration, mouthPhase, mouthTarget, mouthBlend, lastMouthTime;
        private string browSequence;
        private float browUntil;
        private Transform wandTrail;
        private Transform wand;
        private AudioSource audio;
        private Camera camera, source;
        private AudioListener lessonListener, sourceListener;
        private bool restoreListener;
        private Vector3 initial;
        private Quaternion orientation;
        private bool initialized;

        internal SpellLessonView(Transform root, UnrealPackage map, UnrealPackage game,string shapeName,
            ActorProperties board, ActorProperties camera, List<ActorProperties> knots, byte lessonShape, string group)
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
            sounds = root.GetComponent<MapSoundEffects>();
            particles = root.GetComponent<MapParticleEffects>();
            string professorClass = lessonShape == 1 ? "ProfFlitwick" : lessonShape == 2 ? "ProfSprout" : "ProfLockhart";
            foreach (var actor in LevelActors.InLevel(map))
            {
                if (map.ClassName(actor) != professorClass || !ActorProperties.Read(map, actor).PresentIn(group)) continue;
                var model = root.Find(actor.Name)?.GetComponentInChildren<CharacterModel>(true);
                if (model) professors.Add(model);
            }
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
            if (TaggedDefaults.TryObject(game, cls, "attachedParticleClass", out int effect))
                wandParticle = game.ObjectName(effect);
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
            source=PickupHudOverlay.FindView(root);
            if (!source) throw new InvalidDataException("No camera for spell lesson");
            if(!camera)
            {
                var node=new GameObject("Spell lesson camera");
                node.transform.SetParent(root,false);
                camera=node.AddComponent<Camera>();
                Hp2.Rendering.Hp2PostEffect.Ensure(camera);
                lessonListener = node.AddComponent<AudioListener>();
                lessonListener.enabled = false;
            }
            camera.CopyFrom(source);
            camera.enabled=true;
            camera.depth=source.depth+1;
            initial=source.transform.position;
            orientation=source.transform.rotation;
            camera.transform.SetPositionAndRotation(initial,orientation);
            source.enabled=false;
            sourceListener = source.GetComponent<AudioListener>();
            restoreListener = sourceListener && sourceListener.enabled;
            if (sourceListener) sourceListener.enabled = false;
            lessonListener.enabled = restoreListener;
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

        internal void BeginWandLap(Vector3 position)
        {
            EndWandLap();
            ShowWand(position);
            if (!particles || string.IsNullOrEmpty(wandParticle)) return;
            wandTrail = particles.CreateCampaignSpellEmitter(wandParticle, wand.position, null);
            if (wandTrail) wandTrail.SetParent(wand, true);
        }

        internal void EndWandLap()
        {
            if (!wandTrail) return;
            // Stop rendering immediately while Unity releases the old emitter at the end of the frame.
            wandTrail.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(wandTrail.gameObject);
            wandTrail = null;
        }

        internal void SelectProfessor(Vector3 harryPosition)
        {
            professor = null;
            float nearest = float.PositiveInfinity;
            foreach (var candidate in professors)
            {
                if (!candidate || !candidate.gameObject.activeInHierarchy) continue;
                Vector3 delta = candidate.transform.position - harryPosition;
                float distance = delta.x * delta.x + delta.z * delta.z;
                if (distance >= nearest) continue;
                nearest = distance;
                professor = candidate;
            }
            mouthPose = professor ? professor.PrepareBonePose("mouth_root", "mouth_anim") : null;
            mouthRest = professor ? professor.PrepareBonePose("mouth_root", "mouth_rest") : null;
            browRest = professor ? professor.PrepareBonePose("brow_root", "brow_rest") : null;
        }

        internal float Say(DialoguePlayback playback, string id, bool showSubtitle)
        {
            dialogue = playback;
            if (line) playback.Stop(line);
            StopCaption();
            StopMouth();
            var text = playback.LineFor(id);
            DialogueAudio audio = null;
            bool started = professor
                ? playback.TryStart(id, out line, out audio, professor.gameObject, 1.4f)
                : playback.TryStart(id, out line, showSubtitle: false);
            if (started && mouthPose != null) StartMouth(audio?.MouthAmplitude, line.clip.length);
            float duration = started ? line.clip.length + .5f : (text?.Text.Length ?? 0) * .01f + 3f;
            if (showSubtitle) captionVersion = playback.ShowTimedCaption(text?.Text, duration);
            ApplyExpression(text?.Emotion, duration);
            return duration;
        }

        private void ApplyExpression(string expression, float duration)
        {
            StopExpression();
            if (!professor || !professor.FacialAnimations || string.IsNullOrEmpty(expression)) return;
            string sequence = expression.ToLowerInvariant() switch
            {
                "normal" or "rest" or "calm" => "brow_rest",
                "mad" or "upset" or "angry" or "annoyed" or "scolding" or "mean" => "brow_1",
                "sad" or "worried" or "scared" => "brow_2",
                "whisper" or "firm" => "brow_3",
                "happy" or "excited" or "suprised" or "surprised" => "brow_4",
                "smug" or "sarcastic" or "question" => "brow_5",
                _ => expression
            };
            if (professor.PlayBoneSequence("brow_root", sequence, true, 1f, 0f, null))
            {
                browSequence = sequence;
                browUntil = Time.time + duration;
            }
        }
        private void StopExpression()
        {
            if (browSequence == null) return;
            if (professor && professor.TryGetComponent<CutsceneBoneAnimation>(out var channels) &&
                channels.HasOwnedChannel("brow_root", browSequence))
            {
                channels.StopOwnedChannel("brow_root", browSequence);
                browRest?.Invoke(0f);
            }
            browSequence = null;
        }

        private void StartMouth(byte[] amplitude, float duration)
        {
            mouthAmplitude = amplitude;
            maxAmplitude = 0;
            if (amplitude != null)
                foreach (byte sample in amplitude) maxAmplitude = Math.Max(maxAmplitude, sample);
            mouthDuration = duration;
            mouthBlend = 1f;
            lastMouthTime = 0f;
            mouthPhase = mouthTarget = SampleMouth(0f);
        }

        private float SampleMouth(float time)
        {
            if (maxAmplitude == 0 || time >= mouthDuration) return 0f;
            // The original sound package stores unsigned amplitude samples at 50 Hz.
            const float interval = .02f;
            int first = Mathf.Clamp(Mathf.RoundToInt(time / interval - .5f), 0, mouthAmplitude.Length - 1);
            int amplitude = mouthAmplitude[first];
            if (time + interval <= mouthDuration)
            {
                int next = Mathf.Clamp(Mathf.RoundToInt((time + interval) / interval - .5f), 0, mouthAmplitude.Length - 1);
                amplitude = (int)Mathf.Lerp(amplitude, mouthAmplitude[next], time % interval / interval);
            }
            return .7f * amplitude / maxAmplitude;
        }

        internal void UpdateSpeech()
        {
            if (browSequence != null && Time.time >= browUntil) StopExpression();
            if (mouthAmplitude == null) return;
            if (!professor || !line || !line.isPlaying && !AudioListener.pause)
            {
                StopMouth();
                return;
            }
            if (AudioListener.pause) return;
            // The talking slot samples ahead of the current audio cursor before blending.
            const float lookahead = .05f;
            float time = line.timeSamples / (float)line.clip.frequency;
            mouthBlend -= (time - lastMouthTime) / lookahead;
            if (mouthBlend <= 0f)
            {
                mouthBlend = 1f;
                mouthTarget = SampleMouth(time + lookahead);
                lastMouthTime = time;
            }
            mouthPhase = Mathf.Lerp(mouthTarget, mouthPhase, mouthBlend);
            mouthPose(mouthPhase);
        }

        private void StopCaption()
        {
            if (dialogue && captionVersion != 0) dialogue.ClearTimedCaption(captionVersion);
            captionVersion = 0;
        }

        private void StopMouth()
        {
            if (mouthAmplitude != null && professor) mouthRest?.Invoke(0f);
            mouthAmplitude = null;
            maxAmplitude = 0;
        }

        internal void StartWandSound()
        {
            if (sounds && wandSound!=null) sounds.SetAmbientSound(wand,"HPSounds."+wandSound);
        }

        internal void StopWandSound()
        {
            if (!wand) return;
            foreach (var source in wand.GetComponents<AudioSource>())
                if (source.loop) source.Stop();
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

        internal void PlayArrowSound(byte arrow, bool success, Vector3 position)
        {
            if (!sounds) return;
            if (success && hitSounds[arrow] != null) sounds.PlayAt(audio, hitSounds[arrow]);
            if (!success && missSound != null) sounds.PlayAt(root.TransformPoint(position), missSound, MissRadius);
        }

        internal void Close()
        {
            if(shape) shape.Renderer.enabled=false;
            foreach(var model in arrows) if(model) model.Renderer.enabled=false;
            EndWandLap();
            StopWandSound();
            if (line && dialogue) dialogue.Stop(line);
            StopCaption();
            StopMouth();
            StopExpression();
            line = null;
            dialogue = null;
            professor = null;
            mouthPose = mouthRest = browRest = null;
            if (audio) audio.Stop();
            if(wand) wand.gameObject.SetActive(false);
            if(camera) camera.enabled=false;
            if (lessonListener) lessonListener.enabled = false;
            if (sourceListener) sourceListener.enabled = restoreListener;
            if(source) source.enabled=true;
            source=null;
        }

        internal void Dispose()
        {
            if (camera) UnityEngine.Object.Destroy(camera.gameObject);
            if (wand) UnityEngine.Object.Destroy(wand.gameObject);
            if (audio) UnityEngine.Object.Destroy(audio);
            foreach (var texture in textures)
                if (texture) UnityEngine.Object.Destroy(texture);
        }
    }
}
