using System;
using System.Collections.Generic;
using System.IO;
using Hp2.Actors;
using Hp2.Cutscenes;
using Hp2.Geometry;
using Hp2.Packages;
using UnityEngine;

namespace Hp2.Preview
{
    public sealed class MapParticleEffects : MonoBehaviour
    {
        private readonly Dictionary<string, List<ActorProperties>> spawns =
            new Dictionary<string, List<ActorProperties>>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<int, Material> materials = new Dictionary<int, Material>();
        private readonly Dictionary<string, PackageExport> placed = new Dictionary<string, PackageExport>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Transform> attached = new Dictionary<string, Transform>(StringComparer.OrdinalIgnoreCase);
        private UnrealPackage map, particles, engine;
        private PackageExport particleBase;
        private SurfaceTextures textures;

        public static MapParticleEffects Install(UnrealPackage map, Transform parent, string state)
        {
            var effects = parent.gameObject.AddComponent<MapParticleEffects>();
            effects.map = map;
            UnrealPackage game = null;
            foreach (var actor in LevelActors.InLevel(map))
            {
                string typeName = map.ClassName(actor);
                if (typeName == "HogFrontTorch_WithFlame" || typeName == "ArmTorchWithFire" || typeName == "ArmTorch_Sepia")
                {
                    var torch = ActorProperties.Read(map, actor);
                    if (torch.PresentIn(state))
                    {
                        game ??= UnrealPackage.Open(Path.Combine(Path.GetDirectoryName(map.Path), "../System/hgame.u"));
                        var owner = Array.Find(game.Exports, e => e.ClassIndex == 0 && e.Name == typeName);
                        if (TaggedDefaults.TryObject(game, owner, "attachedParticleClass", out int fire) &&
                            TaggedDefaults.TryVector(game, owner, "attachedParticleOffset", out float x, out float y, out float z))
                        {
                            var position = torch.Position + torch.Rotation * (new Vector3(y, z, x) * .0254f);
                            var flame = effects.CreateEmitter(game.ObjectName(fire), parent, position, true);
                            if (flame) flame.rotation = Quaternion.FromToRotation(Vector3.forward, Vector3.up);
                        }
                    }
                }
                if (actor.ClassIndex < 0)
                {
                    var type = map.Imports[-actor.ClassIndex-1];
                    if (map.ObjectName(type.OuterIndex) == "HPParticle")
                    {
                        effects.OpenParticles();
                        var cls = Array.Find(effects.particles.Exports, e => e.ClassIndex == 0 && e.Name == type.Name);
                        var data = ActorProperties.Read(map, actor);
                        if (type.Name == "FireHP2_bigtorch1" && data.PresentIn(state))
                        {
                            var flame = effects.CreateEmitter(type.Name, parent, data.Position, true);
                            if (flame) flame.localRotation = data.Rotation;
                        }
                        string cutName = data.CutName;
                        if (cls != null && string.IsNullOrEmpty(cutName))
                            TaggedDefaults.TryString(effects.particles,cls,"CutName",out cutName);
                        if (data.PresentIn(state) && !string.IsNullOrEmpty(cutName) && !effects.placed.ContainsKey(cutName))
                            effects.placed.Add(cutName,actor);
                    }
                }
                if (map.ClassName(actor) != "SpawnThingy") continue;
                var spec = ActorProperties.Read(map, actor);
                if (spec.SpawnClass >= 0 || !spec.PresentIn(state)) continue;
                var import = map.Imports[-spec.SpawnClass - 1];
                if (map.ObjectName(import.OuterIndex) != "HPParticle") continue;
                if (!effects.spawns.TryGetValue(spec.Tag, out var group))
                    effects.spawns.Add(spec.Tag, group = new List<ActorProperties>());
                group.Add(spec);
            }
            return effects;
        }

        public bool SendTrigger(string tag)
        {
            if (!spawns.TryGetValue(tag, out var group)) return false;
            foreach (var spec in group)
            {
                string name = map.ObjectName(spec.SpawnClass);
                if (SpawnAt(name,spec.Position)) Debug.Log("Spawned map particles " + tag + " (" + name + ")");
            }
            return true;
        }

        private void OpenParticles()
        {
            if (particles == null)
            {
                string root = Directory.GetParent(Path.GetDirectoryName(map.Path)).FullName;
                particles = UnrealPackage.Open(Path.Combine(root, "System", "HPParticle.u"));
                textures = new SurfaceTextures(particles);
                engine = UnrealPackage.Open(Path.Combine(root,"System","Engine.u"));
                particleBase = Array.Find(engine.Exports,e => e.Name=="ParticleFX" && e.ClassIndex==0);
            }
        }

        internal bool Attach(string cutName, Transform bone)
        {
            if (!placed.TryGetValue(cutName,out var actor)) return false;
            if (!attached.TryGetValue(cutName,out var emitter) || !emitter)
            {
                emitter = CreateEmitter(map.ClassName(actor), bone, Vector3.zero, true);
                if (!emitter) return false;
                attached[cutName] = emitter;
            }
            emitter.SetParent(bone,false);
            emitter.localPosition = Vector3.zero;
            return true;
        }

        internal bool SpawnAt(string name, Vector3 position) => CreateEmitter(name,transform,position,false);

        internal bool IsEmitting(string cutName) =>
            attached.TryGetValue(cutName,out var emitter) && emitter &&
            emitter.TryGetComponent<OriginalParticleEmitter>(out var source) && source.enabled;

        internal bool SetEmission(string cutName, bool emit)
        {
            if (!placed.TryGetValue(cutName, out var actor)) return false;
            if (!attached.TryGetValue(cutName, out var emitter) || !emitter)
            {
                if (!emit) return true;
                var spec = ActorProperties.Read(map, actor);
                emitter = CreateEmitter(map.ClassName(actor), transform, spec.Position, true);
                if (!emitter) return false;
                emitter.localRotation = spec.Rotation;
                attached[cutName] = emitter;
            }
            emitter.GetComponent<OriginalParticleEmitter>().enabled = emit;
            return true;
        }

        internal Transform CreateEmitter(string name, Transform parent, Vector3 position, bool placedEmitter)
        {
            OpenParticles();
            var cls = Array.Find(particles.Exports, e => e.ClassIndex == 0 && e.Name == name);
            int texture = 0;
            for (var type = cls; type != null; type = type.SuperIndex > 0 ? particles.Exports[type.SuperIndex - 1] : null)
                if (TaggedDefaults.TryObject(particles, type, "Textures", out texture)) break;
            if (texture == 0) return null;
            if (!TaggedDefaults.TryInt(particles, cls, "ParticlesMax", out var limit) && !placedEmitter) return null;
            if (!materials.TryGetValue(texture, out var material))
            {
                var image = textures.Read(texture, false);
                if (image == null) return null;
                var tex = new Texture2D(image.Width, image.Height, TextureFormat.RGBA32, false) { name = image.Name };
                tex.LoadRawTextureData(image.Rgba);
                tex.Apply(false, true);
                material = new Material(Resources.Load<Shader>("Hp2Particle")) { mainTexture = tex };
                materials.Add(texture, material);
            }
            var emitter = new GameObject(name);
            emitter.transform.SetParent(parent, false);
            emitter.transform.localPosition = position;
            emitter.AddComponent<OriginalParticleEmitter>().Configure(particles, cls, limit, material, engine, particleBase);
            return emitter.transform;
        }
        private void OnDestroy()
        {
            foreach (var material in materials.Values)
            {
                Destroy(material.mainTexture);
                Destroy(material);
            }
        }
    }
}
