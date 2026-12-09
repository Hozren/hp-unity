using System;
using System.Collections;
using Hp2.Actors;
using Hp2.Cutscenes;
using Hp2.Models;
using Hp2.Player;
using Hp2.Preview;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Hp2.Spells
{
    internal sealed class GnomeAI : MonoBehaviour, IMapCheckpoint
    {
        private CharacterModel model;
        private Transform player;
        private CampaignState state;
        private MapBeanPickups pickups;
        private Vector3 home;
        private float speed = 3.81f;
        private float nextWander, nextSteal;
        private Vector3 wander;
        private Transform beanTarget;
        private int held;
        private bool running, runningWithCargo;
        private GameObject carry;
        private Action unregisterSpell;
        private bool knocked;
        private enum KnockStage { Falling, FirstRest, FirstDizzy, SecondRest, SecondDizzy, Rising }
        private KnockStage knockStage;
        private float knockAt;
        private int lives = 2;
        private float dropHalfHeight;

        internal static void Install(Transform host, CharacterModel skin, Transform harry, float groundSpeed,
            float collisionHeight)
        {
            var gnome = host.gameObject.AddComponent<GnomeAI>();
            gnome.model = skin;
            gnome.player = harry;
            gnome.home = host.position;
            gnome.wander = host.position;
            gnome.speed = (groundSpeed > 0 ? groundSpeed : 150f) * .0254f;
            gnome.dropHalfHeight = collisionHeight;
            skin?.SetIdle(MovementClip(false, false));
        }

        private void Update()
        {
            if (player == null && MapSavePoints.Current != null) player = MapSavePoints.Current.Player;
            if (player == null) return;
            if (state == null) state = MapSavePoints.Current != null ? MapSavePoints.Current.State : null;
            if (pickups == null) pickups = GetComponentInParent<MapBeanPickups>();

            if (unregisterSpell == null && state != null)
            {
                var spells = GetComponentInParent<SpellInteraction>();
                if (spells != null)
                {
                    unregisterSpell = spells.RegisterSpawned(name,
                        new ActorProperties { CollideActors = true, ProjTarget = true, VulnerableToSpell = 13 },
                        time => { KnockDown(); return true; },
                        () => transform.position, () => this && isActiveAndEnabled);
                }
            }
            if (knocked) { UpdateKnocked(); return; }
            if (state == null) return;
            UpdateCarry();

            Vector3 position = transform.position;
            if (held >= 15)
            {
                Move(home);
                if (Vector3.Distance(position, home) < .6f) { held = 0; Idle(); }
                return;
            }

            float verticalReach = Mathf.Max(.4f, dropHalfHeight + .35f);
            if (beanTarget && (!beanTarget.gameObject.activeInHierarchy ||
                Mathf.Abs(beanTarget.position.y - position.y) > verticalReach ||
                (beanTarget.position - position).sqrMagnitude > 6.1f * 6.1f))
                beanTarget = null;
            if (!beanTarget && pickups != null)
                pickups.TryFindNearest(position, 6.1f, out beanTarget, verticalReach: verticalReach);
            if (beanTarget)
            {
                Vector3 at = beanTarget.position;
                Vector3 offset = at - position;
                if (offset.x * offset.x + offset.z * offset.z < .8f * .8f)
                {
                    if (pickups.TryClaim(beanTarget))
                    {
                        held++;
                        Debug.Log($"Gnome collected bean, held={held}");
                        UpdateCarry();
                        model?.PlaySequence("Pickup", false, 1, .1f, Idle);
                    }
                    beanTarget = null;
                }
                else Move(at);
                return;
            }

            float distance = Vector3.Distance(position, player.position);
            if (state.BeanCount > 0 && distance < 12f)
            {
                Move(player.position);
                if (distance < 1.1f && Time.time >= nextSteal)
                {
                    nextSteal = Time.time + 2f;
                    int count = Mathf.Min(Random.Range(1, 6), state.BeanCount);
                    int removed = state.RemoveBeans(count);
                    var controller = player.GetComponent<CharacterController>();
                    var origin = controller ? controller.transform.TransformPoint(controller.center) +
                        Vector3.up * (controller.height * .5f + .762f) : player.position + Vector3.up * .762f;
                    pickups?.Drop(origin, removed);
                    model?.PlaySequence("runattack", false, 1, .1f, Idle);
                    Debug.Log($"Gnome stole {removed} beans, left={state.BeanCount}");
                }
                return;
            }

            if (Time.time >= nextWander || Vector3.Distance(position, wander) < .7f)
            {
                nextWander = Time.time + Random.Range(2f, 4f);
                wander = home + new Vector3(Random.Range(-5f, 5f), 0f, Random.Range(-5f, 5f));
            }
            Move(wander);
        }

        private void Move(Vector3 target)
        {
            Vector3 delta = target - transform.position;
            delta.y = 0f;
            if (delta.sqrMagnitude < .01f) { Idle(); return; }
            transform.position += delta.normalized * speed * Time.deltaTime;
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(delta), 8f * Time.deltaTime);
            bool carrying = held > 0;
            if ((!running || runningWithCargo != carrying) && model?.ActiveOneShot == null)
            {
                running = true;
                runningWithCargo = carrying;
                model?.PlaySequence(MovementClip(true, carrying), true);
            }
        }

        internal static string MovementClip(bool moving, bool carrying) =>
            moving ? (carrying ? "runcarryobject" : "runnormal") : (carrying ? "idlecarryobject" : "Breath");

        private void Idle()
        {
            if (!running || model?.ActiveOneShot != null) return;
            running = false;
            model?.PlaySequence(MovementClip(false, held > 0), true);
        }

        private void KnockDown()
        {
            beanTarget = null;
            DropHeld();
            running = false;
            if (lives > 0) lives--;
            knocked = true;
            knockStage = KnockStage.Falling;
            knockAt = Time.time + (model ? model.SequenceDuration("KnockBack") + .1f : 1.9f);
            model?.PlaySequence("KnockBack", tween: .1f, holdAtEnd: true);
            Debug.Log($"Gnome Flipendo knockdown {name}, lives={lives}");
        }

        // HGame GNOME stateGettingUp: downbreath 3 s, downdizzy, downbreath 2 s,
        // downdizzy; then get up unless Lives is exhausted.
        private void UpdateKnocked()
        {
            if (Time.time < knockAt) return;
            switch (knockStage)
            {
                case KnockStage.Falling:
                    BeginKnockStage(KnockStage.FirstRest, "downbreath", 3f, true);
                    Debug.Log("Gnome downbreath " + name);
                    break;
                case KnockStage.FirstRest:
                    BeginKnockStage(KnockStage.FirstDizzy, "downdizzy");
                    Debug.Log("Gnome downdizzy " + name);
                    break;
                case KnockStage.FirstDizzy:
                    BeginKnockStage(KnockStage.SecondRest, "downbreath", 2f, true);
                    break;
                case KnockStage.SecondRest:
                    BeginKnockStage(KnockStage.SecondDizzy, "downdizzy");
                    break;
                case KnockStage.SecondDizzy:
                    if (lives > 0) BeginKnockStage(KnockStage.Rising, "GetUp");
                    else BeginKnockStage(KnockStage.FirstRest, "downbreath", 3f, true);
                    break;
                case KnockStage.Rising:
                    knocked = false;
                    model?.PlaySequence(MovementClip(false, held > 0), true);
                    Debug.Log("Gnome got up " + name);
                    break;
            }
        }

        private void BeginKnockStage(KnockStage stage, string sequence, float rest = 0f, bool loop = false)
        {
            knockStage = stage;
            knockAt = Time.time + (loop ? rest : model ? model.SequenceDuration(sequence) : 0f);
            model?.PlaySequence(sequence, loop, holdAtEnd: !loop);
        }

        internal void DropHeld()
        {
            if (held <= 0) return;
            pickups?.Drop(transform.position + Vector3.up * (dropHalfHeight + .762f), held);
            held = 0;
            UpdateCarry();
            Debug.Log("Gnome dropped held beans");
        }

        private void OnDestroy() => unregisterSpell?.Invoke();

        private void UpdateCarry()
        {
            if (held <= 0)
            {
                if (carry) carry.SetActive(false);
                return;
            }
            if (carry == null)
            {
                carry = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                carry.name = "Gnome carried bean";
                carry.transform.SetParent(transform, false);
                carry.transform.localScale = Vector3.one * .12f;
                var collider = carry.GetComponent<Collider>(); if (collider) Destroy(collider);
                var renderer = carry.GetComponent<Renderer>();
                if (renderer) renderer.material.color = new Color(.95f, .65f, .1f);
            }
            carry.SetActive(true);
            carry.transform.position = transform.position + Vector3.up * 1.05f + transform.forward * .15f;
        }

        [System.Serializable] private sealed class Snapshot
        {
            public Vector3 wander;
            public int lives, held;
            public bool running, runningWithCargo, knocked;
            public KnockStage stage;
            public float knockWait, wanderWait, stealWait;
        }

        public string CaptureCheckpoint() => JsonUtility.ToJson(new Snapshot {
            wander = wander,
            lives = lives, held = held, running = running, runningWithCargo = runningWithCargo,
            knocked = knocked, stage = knockStage, knockWait = Mathf.Max(0f, knockAt - Time.time),
            wanderWait = Mathf.Max(0f, nextWander - Time.time), stealWait = Mathf.Max(0f, nextSteal - Time.time)
        });

        public void RestoreCheckpoint(string json)
        {
            var saved = JsonUtility.FromJson<Snapshot>(json);
            StopAllCoroutines();
            wander = saved.wander;
            beanTarget = null;
            lives = saved.lives;
            held = saved.held;
            running = saved.running;
            runningWithCargo = saved.runningWithCargo;
            knocked = saved.knocked;
            knockStage = saved.stage;
            knockAt = Time.time + saved.knockWait;
            nextWander = Time.time + saved.wanderWait;
            nextSteal = Time.time + saved.stealWait;
            UpdateCarry();
            if (!knocked && isActiveAndEnabled) StartCoroutine(ResumeVisualTransition());
        }

        private IEnumerator ResumeVisualTransition()
        {
            yield return null;
            if (!knocked && model && !model.OnSequenceFinished("Pickup", Idle, completeIfHeld: true))
                model.OnSequenceFinished("runattack", Idle, completeIfHeld: true);
        }
    }
}
