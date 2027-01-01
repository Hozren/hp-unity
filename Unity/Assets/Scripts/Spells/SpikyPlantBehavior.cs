using System;
using System.Collections.Generic;
using System.IO;
using Hp2.Actors;
using Hp2.Cutscenes;
using Hp2.Models;
using Hp2.Music;
using Hp2.Packages;
using Hp2.Player;
using Hp2.Preview;
using UnityEngine;

namespace Hp2.Spells
{
    internal sealed class SpikyPlantBehavior : MonoBehaviour, IMapCheckpoint
    {
        private const float Unit = .0254f;
        // ZoneInfo.ZoneGravity and SpikyPlantSpike collision defaults in the original packages.
        private const float Gravity = -512f;
        private const float SpikeRadius = 5f * Unit, SpikeHalfHeight = 2f * Unit;
        private const float SpikeLifetime = 140f;
        private enum Phase { Waiting, Idle, Regrowing, Wilting, Wilted }

        [Serializable]
        private sealed class Spike
        {
            public Vector3 position, velocity;
            public float pitch, remaining = SpikeLifetime;
            [NonSerialized] public Transform visual;
        }

        [Serializable]
        private sealed class Snapshot
        {
            public Phase phase;
            public float remaining;
            public string bareVisual;
            public List<Spike> spikes = new List<Spike>();
        }

        private Snapshot state = new Snapshot();
        private ActorProperties data;
        private CharacterModel plant, bare;
        private PackageExport bareMesh, spikeMesh;
        private UnrealPackage models;
        private Transform root;
        private CharacterController harry;
        private CutsceneDirector cutscene;
        private MapSavePoints health;
        private Action reactToSpike;
        private MapSoundEffects sounds;
        private MapParticleEffects particles;
        private WorldLights lights;
        private AudioSource audioSource;
        private Collider blocker;
        private bool deferBlocker;
        private string cutName;

        internal static void Install(UnrealPackage map, Transform root, SpellInteraction spells,
            MapLightSettings settings, string stateAtLoad)
        {
            UnrealPackage models = null;
            PackageExport bareMesh = null, spikeMesh = null;
            foreach (var actor in LevelActors.InLevel(map))
            {
                if (!settings.IsSubclassOf(map, actor.ClassIndex, "SpikyPlant")) continue;
                var data = settings.Read(actor).CloneLighting();
                var host = root.Find(actor.Name);
                if (!host || !data.PresentIn(stateAtLoad)) continue;
                var model = host.GetComponentInChildren<CharacterModel>(true);
                if (!model) continue;
                if (models == null)
                {
                    models = UnrealPackage.Open(Path.Combine(Path.GetDirectoryName(map.Path), "../System/HPModels.u"));
                    bareMesh = Array.Find(models.Exports, item => item.Name == "skspikybushnothornsMesh");
                    spikeMesh = Array.Find(models.Exports, item => item.Name == "skSpikyPlantSpikeMesh");
                }
                if (bareMesh == null || spikeMesh == null) continue;
                var bush = host.gameObject.AddComponent<SpikyPlantBehavior>();
                bush.data = data;
                bush.root = root;
                bush.plant = model;
                bush.models = models;
                bush.bareMesh = bareMesh;
                bush.spikeMesh = spikeMesh;
                bush.cutName = string.IsNullOrEmpty(data.CutName) ? actor.Name : data.CutName;
                bush.harry = root.GetComponentInChildren<CharacterController>(true);
                bush.health = root.GetComponent<MapSavePoints>();
                bush.reactToSpike = spells.ReactToPlantSpike;
                bush.sounds = root.GetComponent<MapSoundEffects>();
                bush.particles = root.GetComponent<MapParticleEffects>();
                bush.lights = root.GetComponent<WorldLights>();
                bush.audioSource = host.gameObject.AddComponent<AudioSource>();
                bush.audioSource.spatialBlend = 1f;
                bush.audioSource.playOnAwake = false;
                bush.Wait();
                bush.InstallBlocker();
                spells.Register(actor, data, _ => bush.Fire(permanent: true), () => host.position,
                    () => bush.isActiveAndEnabled && bush.HasThorns && bush.harry && !bush.InCutscene);
            }
        }

        private bool HasThorns => state.phase == Phase.Waiting || state.phase == Phase.Idle;
        private bool BlocksHarry => data.CollideActors && data.BlocksPlayers &&
            (HasThorns || state.phase == Phase.Regrowing);
        private bool InCutscene => cutscene && (cutscene.PlayerCaptured || cutscene.HoldsActor(cutName));

        private void Start() => cutscene = root.GetComponent<CutsceneDirector>();

        private void InstallBlocker()
        {
            float scale = transform.lossyScale.y;
            blocker = MapBlockers.Create(transform, "Spiky plant collision", new ActorProperties
            {
                CollisionRadius = data.CollisionRadius / scale,
                CollisionHeight = data.CollisionHeight / scale
            }, playersOnly: true);
            if (blocker is MeshCollider cylinder) cylinder.convex = true;
            RestoreBlocker();
        }

        private void RestoreBlocker()
        {
            // A checkpoint can place Harry inside a cylinder before it is restored.
            deferBlocker = BlocksHarry && HarryOverlapsBlocker();
            blocker.enabled = BlocksHarry && !deferBlocker;
        }

        private bool HarryOverlapsBlocker()
        {
            if (!harry) return false;
            var offset = PlayerCenter - transform.position;
            float reach = data.CollisionRadius + harry.radius;
            return Mathf.Abs(offset.y) < data.CollisionHeight + harry.height * .5f &&
                offset.x * offset.x + offset.z * offset.z < reach * reach;
        }

        internal bool CanBump => isActiveAndEnabled && HasThorns && !InCutscene;
        internal bool BumpByHarry() => CanBump && Fire(permanent: true);

        private void Wait()
        {
            state.phase = Phase.Waiting;
            state.remaining = UnityEngine.Random.Range(0, 2);
        }

        private void Update()
        {
            if (!harry || InCutscene) return;
            AdvanceSpikes();
            if (!isActiveAndEnabled || state.phase == Phase.Wilted) return;
            if (deferBlocker && !HarryOverlapsBlocker())
            {
                deferBlocker = false;
                blocker.enabled = BlocksHarry;
            }
            state.remaining -= Time.deltaTime;
            if (state.remaining > 0f) return;
            switch (state.phase)
            {
                case Phase.Waiting:
                    plant.PlaySequence("Idle", holdAtEnd: true);
                    state.phase = Phase.Idle;
                    state.remaining = plant.SequenceDuration("Idle");
                    break;
                case Phase.Idle:
                    if (EnemyRules.WithinSight((PlayerCenter - transform.position).sqrMagnitude, data.SpiderSightRadius * Unit))
                        Fire(permanent: false);
                    else Wait();
                    break;
                case Phase.Regrowing:
                    ShowBare(false);
                    Debug.Log($"{name} regrew spikes");
                    Wait();
                    state.remaining += .05f;
                    break;
                case Phase.Wilting:
                    sounds?.PlayAt(audioSource, "Critters_sfx.spiky_bush_wilt");
                    state.phase = Phase.Wilted;
                    break;
            }
        }

        private Vector3 PlayerCenter => harry.transform.TransformPoint(harry.center);

        private bool Fire(bool permanent)
        {
            if (!HasThorns || !harry) return false;
            sounds?.PlayAt(audioSource, UnityEngine.Random.value < .5f
                ? "Critters_sfx.spiky_bush_shoot1" : "Critters_sfx.spiky_bush_shoot2");
            Vector3 start = transform.position + Vector3.up * (transform.localScale.x * 3f * Unit);
            Vector3 aim = PlayerCenter + Vector3.up * (harry.height * .25f) - transform.position;
            float pitch = -Mathf.Atan2(aim.y, new Vector2(aim.x, aim.z).magnitude) * Mathf.Rad2Deg;
            for (int i = 0; i < data.NumberOfSpikes; i++)
            {
                Vector3 direction = Quaternion.Euler(pitch, 360f * i / data.NumberOfSpikes, 0f) * Vector3.forward;
                var spike = new Spike { position = start, velocity = direction * (data.SpikeSpeed * Unit), pitch = pitch };
                BuildSpike(spike);
                state.spikes.Add(spike);
            }
            state.phase = permanent ? Phase.Wilting : Phase.Regrowing;
            state.remaining = permanent ? 1f : data.DurationNoSpikes;
            if (permanent)
            {
                deferBlocker = false;
                blocker.enabled = false;
            }
            ShowBare(true);
            bare.PlaySequence(permanent ? "wither" : "Hold", holdAtEnd: true);
            Debug.Log($"{name} fired {data.NumberOfSpikes} spikes ({state.phase})");
            return true;
        }

        private void ShowBare(bool show)
        {
            plant.Renderer.enabled = !show;
            if (show && !bare)
            {
                bare = CharacterModel.Create(models, bareMesh, transform);
                bare.transform.localPosition = plant.transform.localPosition;
                bare.transform.localRotation = plant.transform.localRotation;
                bare.transform.localScale = plant.transform.localScale;
                lights?.RegisterModel(bare, transform, data);
            }
            if (bare) bare.Renderer.enabled = show;
        }

        private void BuildSpike(Spike spike)
        {
            var model = CharacterModel.Create(models, spikeMesh, root);
            spike.visual = model.transform;
            spike.visual.localScale *= transform.localScale.x;
            PositionSpike(spike);
            lights?.RegisterModel(model, spike.visual, data);
            // SpikyBushSmoke inherits all emitter settings from SB_FlyingLeaves.
            var smoke = particles?.CreateEmitter("SB_FlyingLeaves", root, root.InverseTransformPoint(spike.position), false);
            if (smoke) smoke.GetComponent<OriginalParticleEmitter>().FollowPawn(spike.visual, Vector3.zero, false);
        }

        private static void PositionSpike(Spike spike)
        {
            spike.visual.position = spike.position;
            if (spike.velocity.sqrMagnitude > .0001f)
                spike.visual.rotation = Quaternion.LookRotation(spike.velocity) * Quaternion.Euler(spike.pitch, 0f, 0f);
        }

        private void AdvanceSpikes()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            Vector3 acceleration = Vector3.up * ((data.SpikeLift + Gravity) * Unit);
            for (int i = state.spikes.Count - 1; i >= 0; i--)
            {
                var spike = state.spikes[i];
                spike.remaining -= dt;
                Vector3 step = (spike.velocity + acceleration * (.5f * dt)) * dt;
                spike.velocity += acceleration * dt;
                float distance = step.magnitude;
                var ray = new Ray(spike.position, step.normalized);
                bool wallHit = Physics.Raycast(ray, out var wall, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                bool playerHit = (wallHit && wall.collider == harry) ||
                    ActorCollision.IntersectsCylinder(ray, PlayerCenter, harry.radius + SpikeRadius, harry.height * .5f + SpikeHalfHeight,
                        wallHit ? wall.distance : distance, out _);
                if (wallHit || playerHit || spike.remaining <= 0f)
                {
                    state.spikes.RemoveAt(i);
                    if (playerHit && harry.enabled) health?.Hurt(data.SpikeDamage, reactToSpike);
                    if (root && root.gameObject.activeInHierarchy) RemoveSpike(spike);
                    if (!isActiveAndEnabled) return; // A lethal hit can replace the entire map.
                    continue;
                }
                spike.position += step;
                PositionSpike(spike);
            }
        }

        private void RemoveSpike(Spike spike)
        {
            if (!spike.visual) return;
            lights?.UnregisterRenderer(spike.visual.GetComponent<CharacterModel>().Renderer);
            Destroy(spike.visual.gameObject);
        }

        public string CaptureCheckpoint()
        {
            state.bareVisual = bare ? bare.CaptureVisualState() : null;
            return JsonUtility.ToJson(state);
        }

        public void RestoreCheckpoint(string json)
        {
            foreach (var spike in state.spikes) RemoveSpike(spike);
            state = JsonUtility.FromJson<Snapshot>(json);
            RestoreBlocker();
            ShowBare(!HasThorns);
            if (bare && !string.IsNullOrEmpty(state.bareVisual)) bare.RestoreCheckpoint(state.bareVisual);
            foreach (var spike in state.spikes) BuildSpike(spike);
        }
    }
}
