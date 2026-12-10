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
            internal Quaternion RestRotation;
            internal ActorProperties Data;
            internal bool Final, Touched, BehindWall;
            internal float IdleYaw;
            internal float Remaining, FlightDrawScale;
            internal Vector3 Destination;
            internal PickupHudMotion Flight;
        }

        private readonly List<Star> stars = new List<Star>();
        [Serializable] private sealed class Rows { public List<Row> stars = new List<Row>(); }
        [Serializable] private sealed class Row
        {
            public string name; public Vector3 position, destination; public float remaining; public bool touched, behindWall;
            public float idleYaw, flightDrawScale;
            public Quaternion rotation;
        }
        public string CaptureCheckpoint()
        {
            var data = new Rows();
            foreach (var s in stars) data.stars.Add(new Row {name=s.Actor.name,position=s.Actor.position,destination=s.Destination,
                remaining=s.Remaining,touched=s.Touched,behindWall=s.BehindWall,idleYaw=s.IdleYaw,flightDrawScale=s.FlightDrawScale,rotation=s.Actor.rotation});
            return JsonUtility.ToJson(data);
        }
        public void RestoreCheckpoint(string json)
        {
            var data=JsonUtility.FromJson<Rows>(json);
            for(int i=stars.Count-1;i>=0;i--)
            {
                var star=stars[i];
                star.Flight?.Release();
                var row=data.stars.Find(s=>s.name==star.Actor.name);
                if(row==null){star.Actor.gameObject.SetActive(false); stars.RemoveAt(i); continue;}
                star.Actor.position=row.position; star.Destination=row.destination; star.Remaining=row.remaining; star.Touched=row.touched;
                star.BehindWall = row.behindWall;
                star.IdleYaw = row.idleYaw;
                if (!row.rotation.Equals(default(Quaternion))) star.Actor.rotation = row.rotation;
                if (row.remaining > 0f && star.Data.PickupMaxDrawScale > 0f)
                {
                    star.FlightDrawScale = row.flightDrawScale > 0f ? row.flightDrawScale : star.Data.PickupMaxDrawScale;
                    star.Actor.localScale = Vector3.one * star.FlightDrawScale;
                }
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
                var star = new Star { Actor = actor, Data = data, Final = type == "FinalStar", RestRotation = actor.rotation,
                    Base = attachments ? attachments.GetParent(e) : null };
                if (star.Base)
                {
                    attachments.DisableTransformFollow(e);
                    star.Data = data.CloneLighting();
                    star.BaseOffset = star.Base.InverseTransformPoint(actor.position);
                    star.RestRotation = Quaternion.Inverse(star.Base.rotation) * actor.rotation;
                }
                if (data.PickupFlyTo == 2) star.Flight = new PickupHudMotion(actor, root, star.Data);
                pickups.stars.Add(star);
            }
        }

        private void Update()
        {
            if (Hp2.Player.CampaignPauseMenu.DebugOpen) return;
            bool canCollect = player && player.enabled;
            var center = canCollect ? player.transform.TransformPoint(player.center) : default;
            Camera view = null;
            for (int i = stars.Count - 1; i >= 0; i--)
            {
                var star = stars[i];
                if (!star.Actor || !star.Actor.gameObject.activeInHierarchy) continue;
                if (!star.Touched)
                {
                    var restRotation = star.RestRotation;
                    if (star.Base)
                    {
                        star.Actor.position = star.Base.TransformPoint(star.BaseOffset);
                        restRotation = star.Base.rotation * restRotation;
                        star.Data.Position = star.Actor.position;
                        star.Data.Rotation = restRotation;
                    }
                    // PHYS_Rotating adds yaw in map space while the base carries the star.
                    star.IdleYaw = (star.IdleYaw + star.Data.YawRate * Time.deltaTime) % 360f;
                    star.Actor.rotation = Quaternion.AngleAxis(star.IdleYaw, Vector3.up) * restRotation;
                    if (!canCollect) continue;
                    var sample = star.Base ? center : center - (star.Actor.position - star.Data.Position);
                    if (!TriggerVolume.Overlaps(star.Data, sample, player.radius, player.height * .5f)) continue;
                    BeginPickup(star, ref view);
                }
                if (!canCollect) continue;
                if (star.Remaining > 0)
                {
                    float delta = Time.deltaTime;
                    if (star.Remaining == star.Data.PickupFlyTime && delta >= star.Remaining)
                    {
                        delta = star.Remaining * PickupFlight.InitialSamplePhase;
                        if (Environment.GetEnvironmentVariable("HP2_MECH_TRACE_PICKUP") == "1")
                            Debug.Log($"Challenge star flight recovered after a long frame {name}/{star.Actor.name}");
                    }
                    star.Remaining -= delta;
                    if (star.Remaining > 0)
                    {
                        if (!view) view = PickupHudOverlay.FindView(transform);
                        star.Flight?.Step(star.Destination, star.Remaining, delta, view, ref star.BehindWall);
                    }
                    if (star.Data.PickupMaxDrawScale > 0f && star.Remaining > 0f && Time.deltaTime > 0f)
                    {
                        star.FlightDrawScale = PickupFlight.ShrinkHudDrawScale(star.FlightDrawScale, star.Data.PickupMinDrawScale);
                        star.Actor.localScale = Vector3.one * star.FlightDrawScale;
                    }
                    if (star.Remaining > 0) continue;
                }
                star.Flight?.Release();
                stars.RemoveAt(i);
                star.Actor.gameObject.SetActive(false);
                Send(star.Data.EventToSendOnPickup);
                if (director) director.PickUpChallengeStar(star.Final);
                if (star.Final) Send(star.Data.Event);
                Debug.Log($"Collected {(star.Final ? "final" : "challenge")} star {star.Actor.name}");
            }
        }

        internal IEnumerable<(string Name, bool Final)> DebugAvailableStars()
        {
            foreach (var star in stars)
                if (star.Actor && star.Actor.gameObject.activeInHierarchy && !star.Touched)
                    yield return (star.Actor.name, star.Final);
        }

        internal bool DebugPickUp(string name)
        {
            var star = stars.Find(item => item.Actor && item.Actor.gameObject.activeInHierarchy &&
                !item.Touched && item.Actor.name == name);
            if (star == null || !player || !player.enabled) return false;
            Camera view = null;
            BeginPickup(star, ref view);
            return true;
        }

        private void BeginPickup(Star star, ref Camera view)
        {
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
                if (!view) view = PickupHudOverlay.FindView(transform);
                if (view)
                {
                    Rect icon = PickupBanner.IconRect(PickupBanner.Kind.Star);
                    star.Destination = view.ScreenToWorldPoint(new Vector3(icon.x + icon.width * .25f,
                        Screen.height - (icon.y + icon.height * .25f), PickupFlight.HudDepth));
                    star.Remaining = star.Data.PickupFlyTime;
                    if (star.Remaining > 0f && star.Data.PickupMaxDrawScale > 0f)
                    {
                        star.FlightDrawScale = star.Data.PickupMaxDrawScale;
                        star.Actor.localScale = Vector3.one * star.FlightDrawScale;
                    }
                }
            }
        }

        private void OnDisable()
        {
            foreach (var star in stars) star.Flight?.Release();
        }

        private void Send(string tag)
        {
            if (!string.IsNullOrEmpty(tag) && !tag.Equals("None", StringComparison.OrdinalIgnoreCase)) dispatch(tag);
        }
    }
}
