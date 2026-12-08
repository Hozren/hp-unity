using System;
using System.IO;
using Hp2.Actors;
using Hp2.Cutscenes;
using Hp2.Geometry;
using Hp2.Models;
using Hp2.Packages;
using Hp2.Player;
using Hp2.Preview;
using UnityEngine;

namespace Hp2.Spells
{
    internal sealed class HorklumpsPoison : MonoBehaviour, IMapCheckpoint
    {
        private static readonly string[] IdleClips = { "idle1", "Idle2", "idle3" };
        private CharacterModel model;
        private CutsceneDirector director;
        private string cutName;
        private Transform harry;
        private float damage, triggerDistance, nextDecision, nextCloud;
        private Material cloudMaterial;
        private Texture2D cloudTexture;
        private UnrealPackage models;
        private Collider world;
        private CharacterModel stem, head;
        private Vector3 headVelocity;
        private bool headFalling;

        internal static void Install(Transform host, CharacterModel model, Transform player, ActorProperties data,
            string cutName, string gameData, UnrealPackage models, Collider world)
        {
            var mushroom = host.gameObject.AddComponent<HorklumpsPoison>();
            mushroom.model = model;
            mushroom.cutName = cutName;
            mushroom.harry = player;
            mushroom.models = models;
            mushroom.world = world;
            mushroom.damage = data.CloudDamage > 0 ? data.CloudDamage : 10f;
            mushroom.triggerDistance = data.CloudTriggerDistance ?? 5.08f;
            mushroom.nextDecision = Time.time + UnityEngine.Random.Range(0, 2);
            mushroom.nextCloud = Time.time + 2f;
            mushroom.LoadCloud(gameData);
        }

        internal static void Register(PackageExport actor, Transform root, SpellInteraction spells,
            MapLightSettings settings, string stateAtLoad)
        {
            var data = settings.Read(actor).CloneLighting();
            if (!data.PresentIn(stateAtLoad) || data.VulnerableToSpell == 0) return;
            var host = root.Find(actor.Name);
            var mushroom = host ? host.GetComponent<HorklumpsPoison>() : null;
            if (!mushroom) return;
            data.ProjTarget = data.CollideActors = true;
            spells.Register(actor, data, _ => mushroom.Cut(), () => host.position,
                () => mushroom.isActiveAndEnabled && !mushroom.stem);
        }

        private void Start() => director = GetComponentInParent<CutsceneDirector>();

        private void LoadCloud(string gameData)
        {
            try
            {
                var package = UnrealPackage.Open(Path.Combine(gameData, "Textures", "HP_FX.utx"));
                var images = new SurfaceTextures(package);
                int index = Array.FindIndex(package.Exports, e => string.Equals(e.Name, "Smoke4", StringComparison.OrdinalIgnoreCase));
                var image = images.Read(index + 1, true);
                cloudTexture = new Texture2D(image.Width, image.Height, TextureFormat.RGBA32, false) { name = "Horklumps Smoke4" };
                cloudTexture.LoadRawTextureData(image.Rgba);
                cloudTexture.Apply(false, true);
                cloudMaterial = new Material(Resources.Load<Shader>("Hp2Particle")) { mainTexture = cloudTexture };
            }
            catch (Exception error) { Debug.LogWarning("Horklumps cloud texture: " + error.Message); }
        }

        private void Update()
        {
            if (stem)
            {
                if (headFalling) MoveHead();
                return;
            }
            if (harry == null && MapSavePoints.Current != null) harry = MapSavePoints.Current.Player;
            if (Time.time < nextDecision || (director && director.HoldsActor(cutName))) return;
            if (string.Equals(model.ActiveOneShot, "Attack", StringComparison.OrdinalIgnoreCase)) return;
            model.SetIdle(IdleClips[UnityEngine.Random.Range(0, IdleClips.Length)]);
            nextDecision = Time.time + UnityEngine.Random.Range(0, 2);
            if (!harry || (director && director.PlayerCaptured) ||
                Vector3.Distance(harry.position, transform.position) >= triggerDistance) return;
            if (Time.time >= nextCloud)
            {
                nextCloud = Time.time + 2f;
                SpawnCloud(transform.position - Vector3.up * .25f);
            }
            if (model.PlaySequence("Attack", holdAtEnd: true))
                nextDecision += model.SequenceDuration("Attack");
        }

        private bool Cut()
        {
            if (stem || !CreatePieces()) return false;
            headFalling = world != null;
            Vector2 drift = UnityEngine.Random.insideUnitCircle * 2f;
            headVelocity = new Vector3(drift.x, 0f, drift.y);
            SpawnCloud(transform.position);
            return true;
        }

        private bool CreatePieces()
        {
            var stemMesh = Array.Find(models.Exports, item => item.Name == "skhorklumpsStemMesh");
            var headMesh = Array.Find(models.Exports, item => item.Name == "skhorklumpsHeadMesh");
            if (stemMesh == null || headMesh == null) return false;
            stem = CreatePiece("Stem", stemMesh, 0f);
            head = CreatePiece("Head", headMesh, 35f * .0254f);
            stem.PlaySequence("Die", holdAtEnd: true);
            head.SetIdle("idlehead");
            model.Renderer.enabled = false;
            return true;
        }

        private CharacterModel CreatePiece(string name, PackageExport mesh, float height)
        {
            var body = new GameObject(name).transform;
            body.SetParent(transform, false);
            body.position = transform.position + Vector3.up * height;
            return CharacterModel.Create(models, mesh, body);
        }

        private void MoveHead()
        {
            var body = head.transform.parent;
            float step = Time.deltaTime;
            headVelocity += Vector3.down * (950f * .0254f * step);
            Vector3 next = body.position + headVelocity * step;
            Vector3 origin = new Vector3(next.x, body.position.y + .05f, next.z);
            if (world.Raycast(new Ray(origin, Vector3.down), out var floor, origin.y - next.y))
            {
                next.y = floor.point.y;
                headFalling = false;
            }
            body.position = next;
        }

        [Serializable] private sealed class Snapshot
        {
            public float decision, cloud;
            public string stem, head;
            public Vector3 headVelocity;
            public bool headFalling;
        }

        public string CaptureCheckpoint() => JsonUtility.ToJson(new Snapshot {
            decision = Mathf.Max(0f, nextDecision - Time.time), cloud = Mathf.Max(0f, nextCloud - Time.time),
            stem = stem ? stem.CaptureVisualState() : null, head = head ? head.CaptureVisualState() : null,
            headVelocity = headVelocity, headFalling = headFalling
        });

        public void RestoreCheckpoint(string json)
        {
            var saved = JsonUtility.FromJson<Snapshot>(json);
            nextDecision = Time.time + saved.decision;
            nextCloud = Time.time + saved.cloud;
            if (string.IsNullOrEmpty(saved.stem) || string.IsNullOrEmpty(saved.head))
            {
                if (!stem) return;
                Destroy(stem.transform.parent.gameObject);
                Destroy(head.transform.parent.gameObject);
                stem = head = null;
                headFalling = false;
                model.Renderer.enabled = true;
                return;
            }
            if (!stem && !CreatePieces()) return;
            stem.RestoreCheckpoint(saved.stem);
            head.RestoreCheckpoint(saved.head);
            headVelocity = saved.headVelocity;
            headFalling = saved.headFalling && world != null;
        }

        private void SpawnCloud(Vector3 position)
        {
            var host = new GameObject("PoisonCloud");
            host.transform.position = position;
            var ps = host.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = false;
            main.duration = 1.5f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(.8f, 1.4f);
            main.startSize = new ParticleSystem.MinMaxCurve(.35f, .85f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(.05f, .2f);
            main.startColor = new Color(.55f, .2f, .7f, .8f);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 25;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = .35f;
            var emission = ps.emission;
            emission.rateOverTime = 18f;
            var colors = ps.colorOverLifetime;
            colors.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(new Color(.65f, .3f, .85f), 0f), new GradientColorKey(new Color(.5f, .4f, .8f), 1f) },
                new[] { new GradientAlphaKey(.75f, 0f), new GradientAlphaKey(0f, 1f) });
            colors.color = gradient;
            if (cloudMaterial) ps.GetComponent<ParticleSystemRenderer>().sharedMaterial = cloudMaterial;
            ps.Play();
            Destroy(host, 1.7f);
            StartCoroutine(Damage(position));
        }

        private System.Collections.IEnumerator Damage(Vector3 position)
        {
            yield return new WaitForSeconds(.4f);
            if (harry == null) yield break;
            var delta = harry.position - position;
            if (new Vector2(delta.x, delta.z).magnitude > 1.1f || Mathf.Abs(delta.y) > 1.7f) yield break;
            MapSavePoints.Current?.Hurt((int)damage);
            Debug.Log("Horklumps poison hit for " + damage);
        }

        private void OnDestroy()
        {
            if (cloudMaterial) Destroy(cloudMaterial);
            if (cloudTexture) Destroy(cloudTexture);
        }
    }
}
