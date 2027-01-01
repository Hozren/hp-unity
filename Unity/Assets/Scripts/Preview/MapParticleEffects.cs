using System;
using System.Collections.Generic;
using System.IO;
using Hp2.Actors;
using Hp2.Cutscenes;
using Hp2.Geometry;
using Hp2.Packages;
using Hp2.Player;
using UnityEngine;

namespace Hp2.Preview
{
    [DefaultExecutionOrder(200)]
    public sealed class MapParticleEffects : MonoBehaviour, IMapCheckpoint
    {
        private readonly Dictionary<string, List<ActorProperties>> spawns =
            new Dictionary<string, List<ActorProperties>>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<(UnrealPackage, int, bool, bool, bool), Material> materials =
            new Dictionary<(UnrealPackage, int, bool, bool, bool), Material>();
        private readonly Dictionary<(string, int), ProceduralParticleTexture> animatedTextures =
            new Dictionary<(string, int), ProceduralParticleTexture>();
        private readonly Dictionary<Material, ProceduralParticleTexture> animatedMaterials =
            new Dictionary<Material, ProceduralParticleTexture>();
        private readonly Dictionary<UnrealPackage, SurfaceTextures> decoders = new Dictionary<UnrealPackage, SurfaceTextures>();
        private readonly Dictionary<string, PackageExport> particleTypes = new Dictionary<string, PackageExport>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, OriginalParticleEmitter> placed = new Dictionary<string, OriginalParticleEmitter>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, OriginalParticleEmitter> aliases = new Dictionary<string, OriginalParticleEmitter>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, List<OriginalParticleEmitter>> placedByTag =
            new Dictionary<string, List<OriginalParticleEmitter>>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, List<OriginalParticleEmitter>> toggles =
            new Dictionary<string, List<OriginalParticleEmitter>>(StringComparer.OrdinalIgnoreCase);
        private UnrealPackage map, particles, engine;
        private PackageExport particleBase;
        internal IEnumerable<ProceduralParticleTexture> AnimatedTextures => animatedTextures.Values;
        internal ParticleMotion.World MotionWorld { get; private set; }

        [Serializable] private sealed class Saved
        {
            public List<PlacedRow> actors = new List<PlacedRow>();
        }

        [Serializable] private sealed class PlacedRow
        {
            public string name;
            public OriginalParticleEmitter.PlacedState state;
        }

        public static MapParticleEffects Install(UnrealPackage map, Transform parent, string state,
            ISet<PackageExport> consumedMarkers = null)
        {
            var effects = parent.gameObject.AddComponent<MapParticleEffects>();
            effects.map = map;
            var settings = new MapLightSettings(map);
            effects.MotionWorld = new ParticleMotion.World(map, parent.GetComponent<MapSceneContents>(), settings);
            foreach (var actor in LevelActors.InLevel(map))
            {
                if (consumedMarkers?.Contains(actor) == true) continue;
                string typeName = map.ClassName(actor);
                if (settings.IsSubclassOf(map, actor.ClassIndex, "HPawn"))
                    effects.InstallPawnEffects(actor.Name, typeName, settings.Read(actor), state);
                if (settings.IsSubclassOf(map, actor.ClassIndex, "ParticleFX"))
                    effects.InstallPlaced(actor, typeName, settings.Read(actor), state);
                if (map.ClassName(actor) != "SpawnThingy") continue;
                var spec = ActorProperties.Read(map, actor);
                if (spec.SpawnClass >= 0 || !spec.PresentIn(state)) continue;
                var import = map.Imports[-spec.SpawnClass - 1];
                if (map.ObjectName(import.OuterIndex) != "HPParticle") continue;
                if (!effects.spawns.TryGetValue(spec.Tag, out var group))
                    effects.spawns.Add(spec.Tag, group = new List<ActorProperties>());
                group.Add(spec);
            }
            if (map.Path.EndsWith("Adv1Willow.unr",StringComparison.OrdinalIgnoreCase))
                WaterSpray.Install(parent,effects.placed);
            else if(map.Path.EndsWith("Adv8Forest.unr",StringComparison.OrdinalIgnoreCase))
                WaterSpray.InstallMist(parent);
            return effects;
        }

        private void InstallPlaced(PackageExport actor, string typeName, ActorProperties data, string state)
        {
            if (!data.PresentIn(state)) return;
            OpenParticles();
            var source = particles;
            if (!particleTypes.TryGetValue(typeName, out var cls))
            {
                if (!typeName.Equals("ParticleFX", StringComparison.OrdinalIgnoreCase)) return;
                source = engine;
                cls = particleBase;
            }
            var node = CreateEmitter(source, cls, actor.Name, transform, data.Position, true, actor: actor);
            if (!node) return;
            var emitter = node.GetComponent<OriginalParticleEmitter>();
            placed.Add(actor.Name, emitter);
            string cutName = data.CutName;
            if (string.IsNullOrEmpty(cutName))
                TaggedDefaults.TryString(source, cls, "CutName", out cutName);
            if (!string.IsNullOrEmpty(cutName) && !aliases.ContainsKey(cutName))
                aliases.Add(cutName, emitter);
            if (string.IsNullOrEmpty(data.Tag)) return;
            if (!placedByTag.TryGetValue(data.Tag, out var placedGroup))
                placedByTag.Add(data.Tag, placedGroup = new List<OriginalParticleEmitter>());
            placedGroup.Add(emitter);
            if (emitter.ToggleOnTrigger)
            {
                if (!toggles.TryGetValue(data.Tag, out var group))
                    toggles.Add(data.Tag, group = new List<OriginalParticleEmitter>());
                group.Add(emitter);
            }
        }

        private void InstallPawnEffects(string name, string type, ActorProperties data, string state)
        {
            if (data.ParticleAttachments == null || !data.PresentIn(state)) return;
            if (type == "HogFrontTorch_WithFlame" || type == "ArmTorchWithFire" || type == "ArmTorch_Sepia")
            {
                foreach (var slot in data.ParticleAttachments)
                {
                    if (string.IsNullOrEmpty(slot.Effect)) continue;
                    // The torch mesh puts the flame at its rotated socket.
                    var flame = CreateEmitter(slot.Effect, transform, data.Position + data.Rotation * slot.Offset, true);
                    if (flame) flame.rotation = Quaternion.FromToRotation(Vector3.forward, Vector3.up);
                }
                return;
            }

            var owner = transform.Find(name);
            if (!owner)
            {
                if (!Array.Exists(data.ParticleAttachments, slot => !string.IsNullOrEmpty(slot.Effect))) return;
                // An invisible pawn can have an emitter without a renderable mesh.
                owner = new GameObject(name).transform;
                owner.SetParent(transform, false);
                owner.SetLocalPositionAndRotation(data.Position, data.Rotation);
            }
            // The anchor script kills its attached web effect immediately when severed.
            AttachPawnEffects(owner, data, type == "AragogWebAnchor");
        }

        internal void AttachPawnEffects(Transform owner, ActorProperties data, bool clearWhenHidden = false)
        {
            if (data.ParticleAttachments == null) return;
            foreach (var slot in data.ParticleAttachments)
            {
                if (string.IsNullOrEmpty(slot.Effect)) continue;
                var effect = CreateEmitter(slot.Effect, transform, transform.InverseTransformPoint(owner.position) + slot.Offset,
                    true, inheritRotation: true);
                if (effect) effect.GetComponent<OriginalParticleEmitter>().FollowPawn(owner, transform.TransformVector(slot.Offset), clearWhenHidden);
            }
        }

        public bool SendTrigger(string tag)
        {
            bool handled = false;
            if (spawns.TryGetValue(tag, out var group))
                foreach (var spec in group)
                {
                    string name = map.ObjectName(spec.SpawnClass);
                    if (SpawnAt(name, spec.Position)) Debug.Log("Spawned map particles " + tag + " (" + name + ")");
                    handled = true;
                }
            if (toggles.TryGetValue(tag, out var emitters))
            {
                foreach (var emitter in emitters)
                    if (emitter) emitter.SetEmission(!emitter.Emitting);
                handled = true;
            }
            return handled;
        }

        internal void TogglePlacedEmission(string tag)
        {
            if (!placedByTag.TryGetValue(tag, out var emitters)) return;
            bool verify = Array.IndexOf(Environment.GetCommandLineArgs(), "--verify-scenes") >= 0;
            foreach (var emitter in emitters)
            {
                if (!emitter) continue;
                emitter.SetEmission(!emitter.Emitting);
                if (verify)
                    Debug.Log($"ParticleTrigger {tag} target={emitter.name} emitting={emitter.Emitting} time={Time.time:F3}");
            }
        }

        private void OpenParticles()
        {
            if (particles == null)
            {
                string root = Directory.GetParent(Path.GetDirectoryName(map.Path)).FullName;
                particles = UnrealPackage.Open(Path.Combine(root, "System", "HPParticle.u"));
                engine = UnrealPackage.Open(Path.Combine(root,"System","Engine.u"));
                particleBase = Array.Find(engine.Exports,e => e.Name=="ParticleFX" && e.ClassIndex==0);
                foreach (var type in particles.Exports)
                    if (type.ClassIndex == 0) particleTypes[type.Name] = type;
            }
        }

        internal bool Attach(string cutName, Transform bone, Transform owner)
        {
            if (!FindPlaced(cutName, out var emitter)) return false;
            emitter.transform.SetParent(bone, false);
            emitter.transform.localPosition = Vector3.zero;
            emitter.SetEmissionOwner(owner);
            return true;
        }

        internal bool SpawnAt(string name, Vector3 position) => CreateEmitter(name,transform,position,false);

        private bool FindPlaced(string name, out OriginalParticleEmitter emitter) =>
            (aliases.TryGetValue(name, out emitter) || placed.TryGetValue(name, out emitter)) && emitter;

        internal bool IsEmitting(string cutName) => FindPlaced(cutName, out var emitter) && emitter.Emitting;

        internal bool SetEmission(string cutName, bool emit)
        {
            if (!FindPlaced(cutName, out var emitter)) return false;
            emitter.SetEmission(emit);
            return true;
        }

        internal Transform CreateEmitter(string name, Transform parent, Vector3 position, bool placedEmitter, bool inheritRotation = false)
        {
            OpenParticles();
            return particleTypes.TryGetValue(name, out var cls) ?
                CreateEmitter(particles, cls, name, parent, position, placedEmitter, inheritRotation) : null;
        }

        internal Transform CreateCampaignSpellEmitter(string name, Vector3 position, Quaternion? flightRotation)
        {
            OpenParticles();
            if (!particleTypes.TryGetValue(name, out var cls)) return null;
            var emitter = CreateEmitter(particles, cls, name, transform, transform.InverseTransformPoint(position),
                false, campaignSpell: true);
            if (emitter && flightRotation.HasValue) emitter.rotation = flightRotation.Value;
            return emitter;
        }

        private Transform CreateEmitter(UnrealPackage source, PackageExport cls, string name, Transform parent, Vector3 position,
            bool placedEmitter, bool inheritRotation = false, PackageExport actor = null, bool campaignSpell = false)
        {
            var textureSource = source;
            int texture = 0;
            if (actor != null && TaggedDefaults.TryObject(map, actor, "Textures", out texture)) textureSource = map;
            else
            {
                bool found = false;
                for (var type = cls; type != null; type = type.SuperIndex > 0 ? source.Exports[type.SuperIndex - 1] : null)
                    if (TaggedDefaults.TryObject(source, type, "Textures", out texture))
                    {
                        found = true;
                        break;
                    }
                if (!found && actor != null && TaggedDefaults.TryObject(engine, particleBase, "Textures", out texture))
                    textureSource = engine;
            }
            if (texture == 0) return null;
            if (!TaggedDefaults.TryInt(source, cls, "ParticlesMax", out var limit) && !placedEmitter && !campaignSpell) return null;
            bool masked = IsMasked(source, cls, actor);
            bool bitmapCutout = masked && source == particles &&
                cls.Name is ("Diffindo_LeavesFx" or "Sticks1" or "Sticks2" or "Sticks3");
            var key = (textureSource, texture, masked, campaignSpell, bitmapCutout);
            if (!materials.TryGetValue(key, out var material))
            {
                if (!decoders.TryGetValue(textureSource, out var textures))
                    decoders.Add(textureSource, textures = new SurfaceTextures(textureSource));
                var animation = GetFireTexture(textures, texture);
                Texture2D tex;
                if (animation != null) tex = animation.Texture;
                else
                {
                    SurfaceImage image;
                    // The DX11 palette path keeps the source RGB of masked palette entries.
                    try { image = textures.Read(texture, bitmapCutout, extendMaskedEdges: false); }
                    catch (Exception error) when (error is IOException || error is InvalidDataException || error is NotSupportedException)
                    {
                        Debug.LogWarning($"Particle texture {name}: {error.Message}");
                        return null;
                    }
                    if (image == null) return null;
                    tex = new Texture2D(image.Width, image.Height, TextureFormat.RGBA32, false) { name = image.Name };
                    tex.LoadRawTextureData(image.Rgba);
                    tex.Apply(false, true);
                }
                material = new Material(Resources.Load<Shader>("Hp2Particle")) { mainTexture = tex };
                materials.Add(key, material);
                if (campaignSpell)
                {
                    material.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.One);
                    material.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcColor);
                    material.SetFloat("_PremultiplyRgb", 1f);
                }
                if (animation != null) animatedMaterials.Add(material, animation);
                if (bitmapCutout || (animation != null && masked))
                {
                    if (bitmapCutout) material.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.One);
                    material.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.Zero);
                    material.SetInt("_DepthWrite", 1);
                    // MaskedAlphaReject of the original DX11 world particle path.
                    material.SetFloat("_Cutout", bitmapCutout ? .8f : .5f);
                    material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
                }
            }
            var emitter = new GameObject(name);
            emitter.transform.SetParent(parent, false);
            emitter.transform.localPosition = position;
            var effect = emitter.AddComponent<OriginalParticleEmitter>();
            bool procedural = animatedMaterials.TryGetValue(material, out var animated);
            effect.Configure(source, cls, limit, material, engine, particleBase, inheritRotation, map, actor, procedural, campaignSpell, bitmapCutout);
            if (procedural) animated.AddEmitter(effect);
            return emitter.transform;
        }

        private bool IsMasked(UnrealPackage source, PackageExport cls, PackageExport actor)
        {
            byte style = 0;
            if (actor != null && TaggedDefaults.TryByte(map, actor, "Style", ref style)) return style == 2;
            for (var type = cls; type != null; type = type.SuperIndex > 0 ? source.Exports[type.SuperIndex - 1] : null)
                if (TaggedDefaults.TryByte(source, type, "Style", ref style)) return style == 2;
            return false;
        }

        private ProceduralParticleTexture GetFireTexture(SurfaceTextures textures, int reference)
        {
            SurfaceTextures.FireImage fire;
            try { fire = textures.ReadProceduralFire(reference); }
            catch (Exception error) when (error is IOException || error is InvalidDataException || error is NotSupportedException)
            {
                return null; // Let the bitmap loader handle other FireTexture layouts.
            }
            if (fire == null || !ProceduralParticleTexture.Supports(fire)) return null;
            var key = (fire.PackagePath, fire.Offset);
            if (!animatedTextures.TryGetValue(key, out var animation))
                animatedTextures.Add(key, animation = new ProceduralParticleTexture(fire));
            return animation;
        }

        private void LateUpdate()
        {
            foreach (var animation in animatedTextures.Values) animation.Update(Time.unscaledDeltaTime);
        }

        public string CaptureCheckpoint()
        {
            if (placed.Count == 0) return null;
            var saved = new Saved();
            foreach (var row in placed)
                if (row.Value) saved.actors.Add(new PlacedRow { name = row.Key, state = row.Value.CapturePlaced() });
            return JsonUtility.ToJson(saved);
        }

        public void RestoreCheckpoint(string json)
        {
            var saved = JsonUtility.FromJson<Saved>(json);
            if (saved?.actors == null) return;
            foreach (var row in saved.actors)
                if (row?.state != null && placed.TryGetValue(row.name, out var emitter) && emitter)
                    emitter.RestorePlaced(row.state);
        }
        private void OnDestroy()
        {
            var textures = new HashSet<Texture>();
            foreach (var material in materials.Values)
            {
                if (textures.Add(material.mainTexture)) Destroy(material.mainTexture);
                Destroy(material);
            }
        }
    }
}
