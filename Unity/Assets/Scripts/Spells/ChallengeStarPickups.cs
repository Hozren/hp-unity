using System;
using System.Collections.Generic;
using Hp2.Actors;
using Hp2.Cutscenes;
using Hp2.Music;
using Hp2.Packages;
using Hp2.Preview;
using UnityEngine;

namespace Hp2.Spells
{
    internal sealed class ChallengeStarPickups : MonoBehaviour, Hp2.Player.IMapCheckpoint
    {
        private sealed class Star
        {
            internal Transform Actor;
            internal Transform Base;
            internal Vector3 BaseOffset;
            internal Quaternion BaseRotation;
            internal ActorProperties Data;
            internal bool Final, Touched;
            internal float Remaining;
            internal Vector3 Destination;
        }

        private readonly List<Star> stars = new List<Star>();
        [Serializable] private sealed class Rows { public List<Row> stars = new List<Row>(); }
        [Serializable] private sealed class Row
        {
            public string name; public Vector3 position, destination; public float remaining; public bool touched;
        }
        public string CaptureCheckpoint()
        {
            var data = new Rows();
            foreach (var s in stars) data.stars.Add(new Row {name=s.Actor.name,position=s.Actor.position,destination=s.Destination,
                remaining=s.Remaining,touched=s.Touched});
            return JsonUtility.ToJson(data);
        }
        public void RestoreCheckpoint(string json)
        {
            var data=JsonUtility.FromJson<Rows>(json);
            for(int i=stars.Count-1;i>=0;i--)
            {
                var star=stars[i];
                var row=data.stars.Find(s=>s.name==star.Actor.name);
                if(row==null){star.Actor.gameObject.SetActive(false); stars.RemoveAt(i); continue;}
                star.Actor.position=row.position; star.Destination=row.destination; star.Remaining=row.remaining; star.Touched=row.touched;
            }
        }
        private CharacterController player;
        private CutsceneDirector director;
        private MapSoundEffects sounds;
        private AudioSource source;
        private Func<string,bool> dispatch;

        internal static void Install(UnrealPackage map, Transform root, string group,
            CutsceneDirector director, Func<string,bool> dispatch)
        {
            ChallengeStarPickups pickups = null;
            var settings = new MapLightSettings(map);
            var placed = LevelActors.InLevel(map);
            var attachments = root.GetComponent<MapMoverAttachments>();
            foreach (var e in placed)
            {
                string type = map.ClassName(e);
                if (type != "ChallengeStar" && type != "FinalStar") continue;
                var data = settings.Read(e);
                if (!data.PickupOnTouch || !data.PresentIn(group)) continue;
                var actor = root.Find(e.Name);
                if (!actor) continue;
                if (!pickups)
                {
                    pickups = root.gameObject.AddComponent<ChallengeStarPickups>();
                    pickups.player = root.GetComponentInChildren<CharacterController>(true);
                    pickups.sounds = root.GetComponent<MapSoundEffects>();
                    pickups.director = director;
                    pickups.dispatch = dispatch;
                }
                var star = new Star { Actor = actor, Data = data, Final = type == "FinalStar",
                    Base = attachments ? attachments.GetParent(e) : null };
                if (star.Base)
                {
                    attachments.DisableTransformFollow(e);
                    star.Data = data.CloneLighting();
                    star.BaseOffset = star.Base.InverseTransformPoint(actor.position);
                    star.BaseRotation = Quaternion.Inverse(star.Base.rotation) * actor.rotation;
                }
                pickups.stars.Add(star);
            }
        }

        private void Update()
        {
            if (!player || !player.enabled) return;
            var center = player.transform.TransformPoint(player.center);
            for (int i = stars.Count - 1; i >= 0; i--)
            {
                var star = stars[i];
                if (!star.Actor || !star.Actor.gameObject.activeInHierarchy) continue;
                if (!star.Touched)
                {
                    if (star.Base)
                    {
                        star.Actor.SetPositionAndRotation(star.Base.TransformPoint(star.BaseOffset), star.Base.rotation * star.BaseRotation);
                        star.Data.Position = star.Actor.position;
                        star.Data.Rotation = star.Actor.rotation;
                    }
                    var sample = star.Base ? center : center - (star.Actor.position - star.Data.Position);
                    if (!TriggerVolume.Overlaps(star.Data, sample, player.radius, player.height * .5f)) continue;
                    star.Touched = true;
                    string sound = star.Data.PickupSound;
                    if (!string.IsNullOrEmpty(star.Data.PickupSound2) && (string.IsNullOrEmpty(sound) || UnityEngine.Random.value < .5f))
                        sound = star.Data.PickupSound2;
                    if (sounds && !string.IsNullOrEmpty(sound))
                    {
                        if (!source) source = player.gameObject.AddComponent<AudioSource>();
                        sounds.PlayAt(source, sound);
                    }
                    if (star.Data.PickupFlyTo == 2)
                    {
                        var camera = player.GetComponentInChildren<Camera>();
                        if (camera)
                        {
                            // StatusGroupStars anchors the HUD icon at (490,4) on a 640-wide canvas.
                            float topInset = (4f + 16f) / 640f * camera.aspect;
                            star.Destination = camera.ViewportToWorldPoint(new Vector3(506f / 640f, 1f - topInset, 150f * .0254f));
                            star.Remaining = star.Data.PickupFlyTime;
                        }
                    }
                }
                if (star.Remaining > 0)
                {
                    star.Actor.position = Vector3.Lerp(star.Actor.position, star.Destination, Time.deltaTime / star.Remaining);
                    star.Remaining -= Time.deltaTime;
                    if (star.Remaining > 0) continue;
                }
                stars.RemoveAt(i);
                star.Actor.gameObject.SetActive(false);
                Send(star.Data.EventToSendOnPickup);
                if (director) director.PickUpChallengeStar(star.Final);
                if (star.Final) Send(star.Data.Event);
                Debug.Log($"Collected {(star.Final ? "final" : "challenge")} star {star.Actor.name}");
            }
        }

        private void Send(string tag)
        {
            if (!string.IsNullOrEmpty(tag) && !tag.Equals("None", StringComparison.OrdinalIgnoreCase)) dispatch(tag);
        }
    }
}
