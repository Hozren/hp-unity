using System;
using System.Collections.Generic;
using System.IO;
using Hp2.Actors;
using Hp2.Dialogue;
using Hp2.Geometry;
using Hp2.Cutscenes;
using Hp2.Models;
using Hp2.Music;
using Hp2.Packages;
using Hp2.Player;
using Hp2.Preview;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Hp2.Spells
{
    internal sealed class PeevesEncounter : MonoBehaviour, IMapCheckpoint
    {
        private const float Unit = .0254f;
        private enum Phase { Idle, Patrol, Pause, Prepare, Throw, Recover, Hit, Defeated }
        [Serializable] private sealed class Shot
        {
            public Vector3 position, direction;
            public float remaining = 8f;
            [NonSerialized] public Transform effect;
        }
        [Serializable] private sealed class State
        {
            public Phase phase;
            public int hits, throwsLeft;
            public bool firstThrow, canPause, triggered;
            public Vector3 target, hitOrigin;
            public Quaternion hitRotation;
            public float elapsed;
            public List<Shot> shots = new List<Shot>();
        }

        private State state = new State();
        private ActorProperties boss, trigger;
        private Vector3 railA, railB;
        private CharacterModel model;
        private CharacterController harry;
        private SpellInteraction spells;
        private MapSoundEffects sounds;
        private AudioSource source;
        private SpellVisuals visuals;
        private Transform root;
        private string gameData;
        private int difficulty;
        private float shotSpeed;
        private readonly BossHealthDisplay display = new BossHealthDisplay();
        private Func<string,bool> dispatch;

        internal static void Install(UnrealPackage package, Transform root, SpellInteraction spells, MapLightSettings settings,
            string stateAtLoad, Func<string,bool> dispatch)
        {
            foreach (var item in LevelActors.InLevel(package))
            {
                if (package.ClassName(item) != "BossRailMove") continue;
                var boss = settings.Read(item).CloneLighting();
                if (!boss.PresentIn(stateAtLoad)) continue;
                var placed = root.Find(item.Name);
                if (!placed) continue;
                var model = placed.GetComponentInChildren<CharacterModel>(true);
                if (!model) continue;
                ActorProperties trigger = null;
                var rail = new List<Vector3>();
                foreach (var other in LevelActors.InLevel(package))
                {
                    var type = package.ClassName(other);
                    if (type != "NavigationPoint" && type != "BossEncounterTrigger") continue;
                    var p = settings.Read(other);
                    if (type == "NavigationPoint" && string.Equals(p.Tag,boss.RailTag,StringComparison.OrdinalIgnoreCase)) rail.Add(p.Position);
                    if (type == "BossEncounterTrigger" && string.Equals(p.Event,boss.Tag,StringComparison.OrdinalIgnoreCase)) trigger = p;
                }
                if (trigger == null || rail.Count < 2 || boss.BossHits <= 0) continue;
                var encounter = placed.gameObject.AddComponent<PeevesEncounter>();
                root.GetComponent<MapSceneContents>().Peeves = encounter;
                encounter.root = root;
                encounter.boss = boss;
                encounter.trigger = trigger;
                encounter.railA = rail[0];
                encounter.railB = rail[1];
                encounter.model = model;
                encounter.harry = root.GetComponentInChildren<CharacterController>(true);
                encounter.spells = spells;
                encounter.dispatch = dispatch;
                encounter.visuals = new SpellVisuals(package,root);
                encounter.sounds = root.GetComponent<MapSoundEffects>();
                encounter.source = placed.gameObject.AddComponent<AudioSource>();
                encounter.source.playOnAwake = false;
                encounter.source.spatialBlend = 1;
                encounter.gameData = Directory.GetParent(Path.GetDirectoryName(package.Path)).FullName;
                string system = Path.Combine(encounter.gameData,"System");
                encounter.difficulty = SpellLesson.ReadDifficulty(Path.Combine(system,"DefUser.ini"));
                var game = UnrealPackage.Open(Path.Combine(system,"hgame.u"));
                var spell = Array.Find(game.Exports,e => e.ClassIndex == 0 && string.Equals(e.Name,"spellEcto",StringComparison.OrdinalIgnoreCase));
                for (var cls = spell; cls != null; cls = cls.SuperIndex > 0 ? game.Exports[cls.SuperIndex-1] : null)
                    if (TaggedDefaults.TryFloat(game,cls,"Speed",out var speed)) { encounter.shotSpeed = speed * Unit; break; }
                boss.CollideActors = boss.ProjTarget = true;
                spells.Register(item,boss,encounter.Hit,() => placed.position,() => encounter.Active);
                Debug.Log("Peeves rail loaded: " + boss.BossHits + " hits, projectile speed " + encounter.shotSpeed);
            }
        }

        private bool Active => state.phase != Phase.Idle && state.phase != Phase.Defeated;
        internal bool Trigger(string tag)
        {
            if (tag.Equals(trigger.Tag,StringComparison.OrdinalIgnoreCase))
            {
                if (!state.triggered) { state.triggered = true; Begin(); }
                return true;
            }
            if (!tag.Equals(boss.Tag,StringComparison.OrdinalIgnoreCase)) return false;
            Begin();
            return true;
        }

        private void Begin()
        {
            if (Active || state.phase == Phase.Defeated) return;
            spells.ExtendedSight = true;
            Patrol();
            DialoguePlayback.GetOrCreate(root.gameObject,gameData).TryStart("PC_PVS_happy01fx",out _);
            Debug.Log("Peeves encounter started");
        }

        private void Patrol()
        {
            state.phase = Phase.Patrol;
            float min = Vector3.Distance(railA,railB) / 5f;
            for (int i=0;i<5;i++)
            {
                state.target = Vector3.Lerp(railA,railB,Random.value);
                if (Vector3.ProjectOnPlane(state.target-transform.position,Vector3.up).magnitude > min) break;
            }
            state.target.y = transform.position.y;
            model.SetIdle("Flying");
        }

        private bool Hit(double now)
        {
            if (!Active) return false;
            state.hits++;
            var dialogue = DialoguePlayback.GetOrCreate(root.gameObject,gameData);
            dialogue.TryStart("peeves_ow0" + (2 + (state.hits-1)%2), out _);
            dialogue.TryStart("peeves_ow_long",out _);
            if (state.hits >= boss.BossHits)
            {
                state.phase = Phase.Defeated;
                spells.ExtendedSight = false;
                foreach (var shot in state.shots) visuals.Finish(shot.effect,23,shot.position,false);
                state.shots.Clear();
                dispatch(boss.BossDefeatedEvent);
                foreach (var ecto in root.GetComponentsInChildren<EctoplasmTargets>()) ecto.RestoreBehindPeeves();
                Debug.Log("Peeves defeated: " + boss.BossDefeatedEvent);
            }
            else if (state.phase != Phase.Hit)
            {
                state.phase = Phase.Hit;
                state.hitOrigin = transform.position;
                state.hitRotation = Quaternion.Euler(0,transform.eulerAngles.y,0);
                state.elapsed = 0;
                model.PlaySequence("prefly",false,1,.3f);
            }
            return true;
        }

        private void Update()
        {
            if (!harry) return;
            if (!state.triggered && harry.enabled && TriggerVolume.Overlaps(trigger,harry.transform.TransformPoint(harry.center),harry.radius,harry.height*.5f))
                Trigger(trigger.Tag);
            if (!Active) return;
            float dt = Time.deltaTime;
            AdvanceShots(dt);
            state.elapsed += dt;
            if (state.phase == Phase.Hit)
            {
                float angle = state.elapsed*4.5f;
                transform.position = state.hitOrigin + state.hitRotation * (Vector3.forward * (.5f-Mathf.Cos(angle)) + Vector3.up*Mathf.Sin(angle)) * (100f*Unit);
                transform.rotation = state.hitRotation * Quaternion.Euler(angle*Mathf.Rad2Deg,0,0);
                if (angle >= Mathf.PI*2) { transform.rotation = state.hitRotation; Patrol(); }
                return;
            }
            Vector3 facing = Vector3.ProjectOnPlane(harry.transform.position-transform.position,Vector3.up);
            if (facing.sqrMagnitude > .001f) transform.rotation = Quaternion.LookRotation(facing);
            if (state.phase == Phase.Patrol)
            {
                float speed = Mathf.Lerp(boss.GroundSpeed.GetValueOrDefault(),boss.EndSpeed,(float)state.hits/boss.BossHits)*Unit;
                if (state.hits > 0) speed *= difficulty == 2 ? 1.8f : difficulty == 1 ? 1.3f : 1f;
                float gap = Vector3.Distance(transform.position,state.target);
                transform.position = Vector3.MoveTowards(transform.position,state.target,speed*dt*Mathf.Clamp01((gap+50*Unit)/(100*Unit)));
                if (gap > speed*dt) return;
                state.elapsed = 0;
                model.PlaySequence("prefly",false,2,.2f);
                if (state.canPause && Random.value < .25f) { state.phase = Phase.Pause; state.canPause = false; return; }
                state.phase = Phase.Prepare;
                state.canPause = true;
                state.throwsLeft = 2 + 2*difficulty;
                if (!state.firstThrow)
                {
                    state.firstThrow = true;
                    if (!string.IsNullOrEmpty(boss.FirstThrowEvent)) dispatch(boss.FirstThrowEvent);
                }
            }
            else if (state.phase == Phase.Pause || state.phase == Phase.Prepare)
            {
                if (state.elapsed < model.SequenceDuration("prefly")*.5f) return;
                if (state.phase == Phase.Pause) Patrol(); else StartThrow();
            }
            else if (state.phase == Phase.Throw && state.elapsed >= 17f/30f)
            {
                var shot = new Shot { position = transform.position, direction = transform.forward };
                shot.effect = visuals.CreateProjectile(23,shot.position);
                state.shots.Add(shot);
                sounds.PlayAt(source,Random.value < .5f ? "Critters_sfx.peeves_throw" : "Critters_sfx.peeves_throw2",Random.Range(.6f,1f),Random.Range(.8f,1.2f));
                state.throwsLeft--;
                state.phase = Phase.Recover;
                state.elapsed = 0;
            }
            else if (state.phase == Phase.Recover && state.elapsed >= (state.throwsLeft > 0 ? .3f : Mathf.Max(0,model.SequenceDuration("throw")-17f/30f)))
            {
                if (state.throwsLeft > 0) StartThrow(); else Patrol();
            }
        }

        private void StartThrow()
        {
            state.phase = Phase.Throw;
            state.elapsed = 0;
            model.PlaySequence("throw",false,1,.2f);
        }

        private void AdvanceShots(float dt)
        {
            for (int i=state.shots.Count-1;i>=0;i--)
            {
                var shot = state.shots[i];
                Vector3 target = harry.transform.TransformPoint(harry.center);
                shot.direction = Vector3.Lerp(shot.direction,(target-shot.position).normalized,Mathf.Min(1,.5f*dt)).normalized;
                Vector3 next = shot.position + shot.direction*shotSpeed*dt;
                bool hit = Physics.Linecast(shot.position,next,out var contact,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                if (hit) next = contact.point;
                shot.position = next;
                if (shot.effect) shot.effect.position = next;
                shot.remaining -= dt;
                if (!hit && shot.remaining > 0) continue;
                visuals.Finish(shot.effect,23,next,hit);
                state.shots.RemoveAt(i);
                if (hit && contact.collider == harry) root.GetComponent<MapSavePoints>()?.Hurt(15);
            }
        }

        public string CaptureCheckpoint() => JsonUtility.ToJson(state);
        public void RestoreCheckpoint(string data)
        {
            state = JsonUtility.FromJson<State>(data);
            spells.ExtendedSight = Active;
            foreach (var shot in state.shots) shot.effect = visuals.CreateProjectile(23,shot.position);
        }

        private void OnGUI()
        {
            if(Active) display.Draw(gameData,"HP2EnemyHealthPeeves",1f-(float)state.hits/boss.BossHits);
        }

        private void OnDestroy()
        {
            visuals?.Dispose();
            display.Dispose();
        }
    }
}
