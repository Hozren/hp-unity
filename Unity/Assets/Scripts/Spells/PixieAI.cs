using System;
using Hp2.Actors;
using Hp2.Models;
using Hp2.Packages;
using Hp2.Player;
using Hp2.Preview;
using UnityEngine;

namespace Hp2.Spells
{
    internal sealed class PixieAI : MonoBehaviour, IMapCheckpoint
    {
        private enum Mode { Waiting, Flying, Hit, Recovering, Spin, Falling, Gone }
        private CharacterModel model;
        private Transform player;
        private string tagName;
        private Vector3 home;
        private float sight = 10.16f;
        private float speed = 3.05f;
        private float damage = 20f;
        private float nextAttack, nextStage, fallUntil, dropSpeed, stunSeconds, halfHeight;
        private int hitsLeft;
        private Mode mode;

        internal static void Install(UnrealPackage map, Transform root, SpellInteraction spells,
            MapLightSettings settings, string stateAtLoad)
        {
            var player = root.GetComponentInChildren<CharacterController>(true);
            foreach (var actor in LevelActors.InLevel(map))
            {
                if (!string.Equals(map.ClassName(actor), "CornishPixie", StringComparison.OrdinalIgnoreCase)) continue;
                var data = settings.Read(actor).CloneLighting();
                if (!data.PresentIn(stateAtLoad)) continue;
                var host = root.Find(actor.Name);
                var skin = host ? host.GetComponentInChildren<CharacterModel>(true) : null;
                if (!skin) continue;
                var pixie = host.gameObject.AddComponent<PixieAI>();
                pixie.model = skin;
                pixie.player = player ? player.transform : null;
                pixie.home = host.position;
                pixie.tagName = data.Tag;
                pixie.mode = data.SpiderWait ? Mode.Waiting : Mode.Flying;
                pixie.sight = (data.SpiderSightRadius > 0f ? data.SpiderSightRadius : 400f) * .0254f;
                pixie.damage = data.ImpDamage ?? 20f;
                pixie.hitsLeft = Mathf.Max(1, data.PixieHits ?? 1);
                pixie.stunSeconds = data.PixieStunSeconds ?? 2f;
                pixie.halfHeight = data.CollisionHeight;
                skin.SetIdle("Fly");
                spells.TrackPixie(pixie);
                if (data.VulnerableToSpell != 0)
                {
                    data.CollideActors = data.ProjTarget = true;
                    spells.Register(actor, data, _ => pixie.Hit(), () => host.position,
                        () => pixie.isActiveAndEnabled && pixie.CanHit);
                }
            }
        }

        internal bool Receive(string tag)
        {
            if (mode != Mode.Waiting || !string.Equals(tag, tagName, StringComparison.OrdinalIgnoreCase)) return false;
            mode = Mode.Flying;
            return true;
        }

        private bool CanHit => mode == Mode.Waiting || mode == Mode.Flying;

        private bool Hit()
        {
            if (!CanHit) return false;
            if (--hitsLeft > 0)
            {
                mode = Mode.Hit;
                model.PlaySequence("stun", holdAtEnd: true);
                nextStage = Time.time + model.SequenceDuration("stun");
            }
            else
            {
                mode = Mode.Spin;
                model.PlaySequence("stunspin", true);
                model.SetSurfaceContact(false);
                var facing = transform.eulerAngles;
                transform.rotation = Quaternion.Euler(0f, facing.y, 0f);
                nextStage = Time.time + .15f;
                fallUntil = Time.time + Mathf.Max(.15f, stunSeconds);
            }
            return true;
        }

        private void Update()
        {
            if (mode != Mode.Flying)
            {
                AdvanceReaction();
                return;
            }
            if (player == null && MapSavePoints.Current != null) player = MapSavePoints.Current.Player;
            if (player == null) return;
            Vector3 position = transform.position;
            float distance = Vector3.Distance(position, player.position);
            if (Time.frameCount % 120 == 0) Debug.Log("Pixie AI distance " + distance + " at " + position);
            Vector3 target = distance < sight
                ? player.position + Vector3.up * 1.4f
                : home + new Vector3(Mathf.Sin(Time.time * .7f), Mathf.Sin(Time.time * 1.3f) * .35f + .8f, Mathf.Cos(Time.time * .6f)) * 2f;
            Vector3 delta = target - position;
            bool close = distance < 1.8f;
            if (close && Time.time >= nextAttack)
            {
                nextAttack = Time.time + 2f;
                if (model.ActiveOneShot == null) model.PlaySequence("Attack", false, 3f, .1f);
                MapSavePoints.Current?.Hurt((int)damage);
                Debug.Log("Pixie attacked for " + damage);
            }
            if (delta.sqrMagnitude > .01f)
            {
                transform.position += delta.normalized * speed * Time.deltaTime;
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(delta), 6f * Time.deltaTime);
            }
        }

        private void AdvanceReaction()
        {
            if (mode == Mode.Waiting || mode == Mode.Gone || Time.time < nextStage) return;
            switch (mode)
            {
                case Mode.Hit:
                    mode = Mode.Recovering;
                    model.PlaySequence("Idle", true);
                    nextStage = Time.time + .1f;
                    break;
                case Mode.Recovering:
                    mode = Mode.Flying;
                    model.PlaySequence("Fly", true);
                    break;
                case Mode.Spin:
                    mode = Mode.Falling;
                    dropSpeed = 0f;
                    break;
                case Mode.Falling:
                    dropSpeed += 950f * .0254f * Time.deltaTime;
                    float distance = dropSpeed * Time.deltaTime;
                    if (Time.time >= fallUntil || Physics.Raycast(transform.position, Vector3.down, distance + halfHeight,
                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                    {
                        mode = Mode.Gone;
                        gameObject.SetActive(false);
                    }
                    else transform.position += Vector3.down * distance;
                    break;
            }
        }

        [Serializable] private sealed class Snapshot
        {
            public Mode mode;
            public float nextAttack, nextStage, fallUntil, dropSpeed;
            public int hits;
        }

        public string CaptureCheckpoint() => JsonUtility.ToJson(new Snapshot {
            mode = mode, hits = hitsLeft, dropSpeed = dropSpeed, nextAttack = Mathf.Max(0f, nextAttack - Time.time),
            nextStage = Mathf.Max(0f, nextStage - Time.time), fallUntil = Mathf.Max(0f, fallUntil - Time.time)
        });

        public void RestoreCheckpoint(string json)
        {
            var saved = JsonUtility.FromJson<Snapshot>(json);
            mode = saved.mode;
            hitsLeft = saved.hits;
            dropSpeed = saved.dropSpeed;
            nextAttack = Time.time + saved.nextAttack;
            nextStage = Time.time + saved.nextStage;
            fallUntil = Time.time + saved.fallUntil;
            gameObject.SetActive(mode != Mode.Gone);
        }
    }
}
