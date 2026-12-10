using System;
using System.Collections.Generic;
using System.IO;
using Hp2.Actors;
using Hp2.Models;
using Hp2.Cutscenes;
using Hp2.Packages;
using Hp2.Preview;
using UnityEngine;

namespace Hp2.Spells
{
    public sealed partial class SpellInteraction : MonoBehaviour, Hp2.Player.IMapCheckpoint
    {
        // SpellCursor.fLOS_Distance in the local HGame class defaults.
        private const float SightDistance = 512f * .0254f;
        internal bool ExtendedSight { get; set; }
        private float Reach => ExtendedSight ? 1000f * .0254f : SightDistance;
        private const float WallTolerance = 5f * .0254f;

        private sealed class Target
        {
            public ActorProperties Data, Gesture;
            public string Name;
            public Collider Brush;
            public Action<Ray> Bump;
            public Func<double, bool> OnHit;
            public Func<Vector3> GetPosition;
            public Func<Quaternion> GetRotation;
            public Func<Pose> GetAttachedPose;
            public Func<bool> IsActive;
            public Pose Pose => GetAttachedPose != null ? GetAttachedPose() : new Pose(
                GetPosition == null ? Data.Position : GetPosition(), GetRotation == null ? Data.Rotation : GetRotation());
            public Vector3 Position => Pose.position;
            public bool Available => !Spent && (IsActive == null || IsActive());
            public Func<Vector3> PaintedMark;
            public Vector3 CursorOffsetAtTarget { get; private set; }
            public Vector3 CursorOffset
            {
                get => ToWorldOffset(CursorOffsetAtTarget);
                set => CursorOffsetAtTarget = GetAttachedPose == null ? value : Quaternion.Inverse(Pose.rotation) * value;
            }
            public Vector3 ToWorldOffset(Vector3 local) => GetAttachedPose == null ? local : Pose.rotation * local;
            public bool Spent;
            public double? LastHit;
        }

        // UClass defaults of baseSpell: eight seconds of flight, two-UU collision cylinder.
        private const float SpellLifetime = 8f;
        private const float SpellRadius = 2f * .0254f;

        private sealed class Projectile
        {
            public byte Type;
            public Target Aim;
            public Vector3 Position, Direction, TargetOffset;
            public double LastTime, Expires;
            public float Speed, Seek;
            public bool SuppressImpact;
            public Transform Visual;
        }

        private readonly List<Projectile> flying = new List<Projectile>();
        public int FlyingCount => flying.Count;

        private readonly List<Target> targets = new List<Target>();

        private MapLightSettings actorSettings;
        private Camera eyes;
        private StandardFollowCamera follow;
        private PreviewMovement movement;
        private Func<string, bool> send;
        private CampaignState state;
        private PlayableHarryVisual playable;
        private bool aiming;
        public bool ReplayInput { get; set; }
        private Target locked;
        private GnomeAI carriedGnome;
        internal GnomeHabitat Gnomes { get; private set; }
        internal bool CarryingGnome => carriedGnome;

        internal bool TryCarryGnome(GnomeAI gnome)
        {
            if ((carriedGnome && carriedGnome != gnome) || (imps && imps.IsCarrying)) return false;
            carriedGnome = gnome;
            return true;
        }

        internal bool ReleaseGnome(GnomeAI gnome)
        {
            if (carriedGnome != gnome) return false;
            carriedGnome = null;
            return true;
        }
        private SpellVisuals visuals;
        private SpellObjectLumos lumos;
        private SpellCursorFx cursor;

        public void Register(PackageExport actor, ActorProperties properties, Func<double, bool> onHit,
            Func<Vector3> getPosition = null, Func<bool> isActive = null, Func<Quaternion> getRotation = null)
        {
            targets.Add(new Target { Name = actor.Name, Data = properties, Gesture = actorSettings.Read(actor), OnHit = onHit,
                GetPosition = getPosition, GetRotation = getRotation, IsActive = isActive });
        }

        internal Action RegisterSpawned(string name, ActorProperties data, Func<double,bool> hit, Func<Vector3> position, Func<bool> active)
        {
            var target = new Target { Name=name, Data=data, Gesture=data, OnHit=hit, GetPosition=position, IsActive=active };
            targets.Add(target);
            return () => targets.Remove(target);
        }

        public void RegisterBrush(PackageExport actor, ActorProperties properties, Collider collider, Action<Ray> onHit)
        {
            targets.Add(new Target { Name = actor.Name, Data = properties, Gesture = actorSettings.Read(actor), Brush = collider, Bump = onHit,
                GetPosition = () => collider.bounds.center, IsActive = () => collider && collider.enabled });
        }

        public static SpellInteraction Install(UnrealPackage map, Transform root,
            Func<string, bool> dispatch, CampaignState state, string stateAtLoad)
        {
            Hp2.Player.PlayerSettings.Load(Path.GetDirectoryName(Path.GetDirectoryName(map.Path)));
            var caster = root.gameObject.AddComponent<SpellInteraction>();
            caster.actorSettings = new MapLightSettings(map);
            caster.send = dispatch;
            caster.playable = root.GetComponentInChildren<PlayableHarryVisual>(true);
            caster.state = state;

            caster.eyes = root.GetComponentInChildren<Camera>(true);
            caster.follow = caster.eyes ? caster.eyes.GetComponent<StandardFollowCamera>() : null;
            caster.movement = root.GetComponentInChildren<PreviewMovement>(true);
            caster.cursor = SpellCursorFx.Create(root, Path.GetDirectoryName(Path.GetDirectoryName(map.Path)));
            var actors = LevelActors.InLevel(map);
            var attachments = root.GetComponent<MapMoverAttachments>();
            foreach (var actor in actors)
            {
                if (!map.ClassName(actor).Equals("spellTrigger", StringComparison.OrdinalIgnoreCase)) continue;
                var properties = ActorProperties.Read(map, actor);
                if (!properties.PresentIn(stateAtLoad)) continue;
                var target = new Target { Name = actor.Name, Data = properties, Gesture = caster.actorSettings.Read(actor) };
                if (properties.Tag == "SaveRon" && properties.Event == "RonFree")
                    target.PaintedMark = WillowSpellMark.Find(root);
                if (attachments && attachments.GetParent(actor))
                    target.GetAttachedPose = () => attachments.TryGetPose(actor, properties.Position, properties.Rotation,
                        out var position, out var rotation) ? new Pose(position, rotation) : new Pose(properties.Position, properties.Rotation);
                caster.targets.Add(target);
            }
            caster.visuals = new SpellVisuals(map, root);
            caster.swordMap = map;
            PlacedSpellTargets.Install(map, root, caster, dispatch, stateAtLoad, state, attachments);
            GridSpellMovers.Install(map, root, caster, stateAtLoad);
            SpellObjectLumos.Install(map, root, caster, dispatch, stateAtLoad);
            caster.lumos = root.GetComponent<SpellObjectLumos>();
            caster.spongify = SpongifyPads.Install(map, root, caster, stateAtLoad);
            caster.Gnomes = new GnomeHabitat(map, root, caster.actorSettings, stateAtLoad, dispatch);
            caster.imps = ImpEncounters.Install(map,root,caster,caster.actorSettings,stateAtLoad,dispatch);
            caster.basilisk = BasiliskEncounter.Install(map,root,caster.actorSettings,dispatch);
            caster.aragog = AragogEncounter.Install(map,root,caster,caster.actorSettings,stateAtLoad,dispatch);
            if (!caster.aragog)
                caster.smallSpiders = SmallSpiderEncounter.Install(map, root, caster.actorSettings, stateAtLoad);
            caster.diffindo=DiffindoObstacles.Install(map,root,caster,dispatch,stateAtLoad);
            caster.forestSpiders=ForestSpiders.Install(map,root,caster,caster.actorSettings,stateAtLoad,dispatch);
            return caster;
        }

        [Serializable] private sealed class TriggerState
        {
            public string name;
            public bool active, spent, projectileTarget;
            public double cooldown;
        }
        [Serializable] private sealed class TriggerSnapshot { public List<TriggerState> targets = new List<TriggerState>(); }

        public string CaptureCheckpoint()
        {
            var snapshot = new TriggerSnapshot();
            foreach (var target in targets)
                snapshot.targets.Add(new TriggerState {
                    name = target.Name, active = target.Data.InitiallyActive, spent = target.Spent, projectileTarget = target.Data.ProjTarget,
                    cooldown = target.LastHit.HasValue ? Math.Max(0, target.LastHit.Value +
                        target.Data.ReTriggerDelay - Time.timeAsDouble) : 0
                });
            return JsonUtility.ToJson(snapshot);
        }

        public void RestoreCheckpoint(string json)
        {
            var saved = new Dictionary<string, TriggerState>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in JsonUtility.FromJson<TriggerSnapshot>(json).targets) saved[row.name] = row;
            foreach (var target in targets)
            {
                if (!saved.TryGetValue(target.Name, out var row)) continue;
                target.Data.InitiallyActive = row.active;
                target.Data.ProjTarget = row.projectileTarget; target.Spent = row.spent;
                target.LastHit = row.cooldown > 0 ? (double?)(Time.timeAsDouble + row.cooldown -
                    target.Data.ReTriggerDelay) : null;
            }
        }

        public bool ReceiveTrigger(string tag)
        {
            bool handled = false;
            foreach (var target in targets)
            {
                var p = target.Data;
                if (target.OnHit != null || target.Bump != null) continue;
                if (!string.Equals(p.Tag, tag, StringComparison.OrdinalIgnoreCase)) continue;
                if (string.Equals(p.InitialState, "OtherTriggerToggles", StringComparison.OrdinalIgnoreCase))
                {
                    p.InitiallyActive = !p.InitiallyActive;
                    p.ProjTarget = !p.ProjTarget;
                }
                else if (string.Equals(p.InitialState, "OtherTriggerTurnsOn", StringComparison.OrdinalIgnoreCase))
                {
                    p.InitiallyActive = true;
                    p.ProjTarget = true;
                }
                else if (string.Equals(p.InitialState, "OtherTriggerTurnsOff", StringComparison.OrdinalIgnoreCase))
                {
                    p.InitiallyActive = false;
                    p.ProjTarget = false;
                }
                else continue;
                handled = true;
            }
            if (lumos) handled |= lumos.ReceiveTrigger(tag);
            if (spongify) handled |= spongify.Trigger(tag);
            if (imps) handled |= imps.Receive(tag);
            if (basilisk) handled |= basilisk.Receive(tag);
            if (aragog) handled |= aragog.Receive(tag);
            if (diffindo) handled |= diffindo.Receive(tag);
            if (forestSpiders) handled |= forestSpiders.Receive(tag);
            if (smallSpiders) handled |= smallSpiders.Receive(tag);
            foreach (var pixie in pixies) if (pixie) handled |= pixie.Receive(tag);
            return handled;
        }

        private SpongifyPads spongify;
        private ImpEncounters imps;
        private readonly List<PixieAI> pixies = new List<PixieAI>();
        internal void TrackPixie(PixieAI pixie) => pixies.Add(pixie);
        private BasiliskEncounter basilisk;
        private AragogEncounter aragog;
        private DiffindoObstacles diffindo;
        private ForestSpiders forestSpiders;
        private SmallSpiderEncounter smallSpiders;
        private DuelEncounter duel;
        private void Start() { duel=GetComponent<DuelEncounter>(); }

        private bool announcedAim;
        private string announcedLock;
        private void Update()
        {
            if (Hp2.Player.CampaignPauseMenu.BlocksGameplayInput) return;
            Advance(Time.timeAsDouble);
            if (!ReplayInput) ApplyInput(Input.GetMouseButtonDown(0), Input.GetMouseButtonUp(0));
            if (movement) movement.Casting = aiming;
            string lockName = locked != null ? locked.Name : null;
            if (aiming != announcedAim || lockName != announcedLock)
            {
                announcedAim = aiming;
                announcedLock = lockName;
                if (aiming && eyes)
                    Debug.Log("CURSOR " + (lockName != null ? "locked " + lockName : "free") + " at " + eyes.transform.position.ToString("F2") + " -> " + eyes.transform.forward.ToString("F2"));
            }
            if (cursor != null)
            {
                if (aiming && eyes)
                {
                    Vector3 position;
                    if (locked != null) position = locked.Position + locked.CursorOffset;
                    else if (Physics.Raycast(eyes.transform.position, eyes.transform.forward, out var hit, 20f, ~0, QueryTriggerInteraction.Ignore)) position = hit.point;
                    else position = eyes.transform.position + eyes.transform.forward * 4f;
                    cursor.Set(true, locked != null, position);
                }
                else cursor.Set(false, false, transform.position);
            }
        }

        public void ApplyInput(bool press, bool release)
        {
            if (duel && duel.Active) { duel.ApplyInput(press,release); return; }

            if (!movement || !movement.enabled || movement.PickingIngredient || movement.NpcAlarm || !eyes)
            {
                CancelSwordCharge();
                aiming = false;
                locked = null;
                return;
            }
            if ((carriedGnome && carriedGnome.CarryInput(press)) || (imps && imps.CarryInput(press)))
            { aiming=false; locked=null; return; }
            if (playable && playable.UsingSword) { ApplySwordInput(press, release); return; }
            if (press) aiming = true;
            if (!aiming) return;
            locked = PickFromCamera();
            if (!release) return;
            if (locked != null && playable && playable.TryWandTip(out var tip))
                Launch(new Ray(tip, (locked.Position + locked.CursorOffset - tip).normalized), locked, Time.timeAsDouble);
            locked = null;
            aiming = false;
        }

        internal void CancelPlayerAim()
        {
            aiming = false;
            locked = null;
            if (movement) movement.Casting = false;
            if (cursor != null) cursor.Set(false, false, transform.position);
            CancelSwordCharge();
            if (duel) duel.CancelPlayerCharge();
        }

        private void OnGUI()
        {
            if (!movement || !movement.enabled || !eyes) return;
            if (locked == null)
            {
                if (aiming && Hp2.Player.PlayerSettings.Crosshair) DrawReticle();
                return;
            }
            var gesture = locked.Gesture;
            float halfWidth = gesture.CollideType < 2 || gesture.CollisionWidth == 0 ? gesture.CollisionRadius :
                Mathf.Min(gesture.CollisionRadius, gesture.CollisionWidth);
            float distance = 1.1f * halfWidth * gesture.GestureSize + .0508f + gesture.GestureDistance;
            var direction = gesture.HorizontalGesture ? -movement.transform.forward : (movement.transform.position - locked.Position).normalized;
            var offset = gesture.HorizontalGesture ? gesture.GestureCenter + direction * distance : locked.CursorOffset;
            var pixel = eyes.WorldToScreenPoint(locked.PaintedMark != null ? locked.PaintedMark() : locked.Position + offset);
            if (pixel.z > 0) visuals.DrawGlyph(locked.Data.VulnerableToSpell, new Vector2(pixel.x, Screen.height - pixel.y));
        }

        private static void DrawReticle()
        {
            float x = Screen.width * .5f, y = Screen.height * .5f;
            float pulse = 1f + .12f * Mathf.Sin(Time.time * 6f);
            float arm = Mathf.Clamp(Screen.height * .012f, 5f, 12f) * pulse;
            var previous = GUI.color;
            GUI.color = new Color(1f, .82f, .25f, .95f);
            GUI.DrawTexture(new Rect(x - arm, y - 1f, arm * 2f, 2f), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(x - 1f, y - arm, 2f, arm * 2f), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(x - 2f, y - 2f, 4f, 4f), Texture2D.whiteTexture);
            GUI.color = previous;
        }

        private void OnDestroy() => visuals?.Dispose();
        public bool Cast(Ray ray, double now, out string targetName)
        {
            var target = Pick(ray);
            targetName = target?.Name;
            if (target == null) return false;
            Launch(ray, target, now);
            return true;
        }

        internal bool CastFromActor(string name, Vector3 origin)
        {
            var target = targets.Find(t => t.Available && (string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(t.Data.CutName, name, StringComparison.OrdinalIgnoreCase)));
            if (target == null || target.Data.VulnerableToSpell == 0) return false;
            Launch(new Ray(origin, (target.Position + target.CursorOffset - origin).normalized), target, Time.timeAsDouble);
            Debug.Log($"Scripted spell {target.Data.VulnerableToSpell} aimed at {target.Name}");
            return true;
        }

        private void Launch(Ray ray, Target target, double now)
        {
            byte type = target.Data.VulnerableToSpell;
            // Values from the local HGame spell subclasses override the base flight defaults.
            float speed = 500f, seek = 7f;
            switch (type)
            {
                case 1: seek = 5f; break;                     // Alohomora
                case 4: speed = 400f; seek = 5f; break;       // Lumos
                case 13: seek = 8f; break;                    // Flipendo
                case 19: seek = 6f; break;                    // Diffindo
                case 20: speed = 400f; seek = 4f; break;      // Skurge
                case 21: speed = 800f; seek = 8f; break;      // Spongify
                case 22: seek = 5f; break;                    // Rictusempra
            }
            flying.Add(new Projectile
            {
                Type = type, Aim = target, TargetOffset = target.CursorOffsetAtTarget, Position = ray.origin, Direction = ray.direction,
                Visual = visuals.CreateProjectile(type, ray.origin), Speed = speed * .0254f, Seek = seek, LastTime = now, Expires = now + SpellLifetime
            });
        }

        public void Advance(double now)
        {
            for (int i = 0; i < flying.Count;)
            {
                var shot = flying[i];
                double end = Math.Min(now, shot.Expires);
                bool finished = false;
                while (!finished && end > shot.LastTime)
                {
                    // The source updates seeking each tick. Bound the integration step
                    // after a long frame while preserving elapsed simulation time.
                    double step = Math.Min(end - shot.LastTime, 1.0 / 60.0);
                    finished = Fly(shot, (float)step);
                    shot.LastTime += step;
                }
                if (finished || now >= shot.Expires)
                {
                    visuals.Finish(shot.Visual, shot.Type, shot.Position, finished && !shot.SuppressImpact);
                    flying.RemoveAt(i);
                }
                else i++;
            }
        }

        private bool Fly(Projectile shot, float delta)
        {
            Vector3 toward = (shot.Aim.Position + shot.Aim.ToWorldOffset(shot.TargetOffset) - shot.Position).normalized;
            shot.Direction = Vector3.Lerp(shot.Direction, toward, Mathf.Min(1f, shot.Seek * delta)).normalized;
            var ray = new Ray(shot.Position, shot.Direction);
            float limit = shot.Speed * delta;
            bool blocked = LimitAtWall(ray, SpellRadius, ref limit, out var wall);
            Target touched = null;
            foreach (var target in targets)
            {
                var p = target.Data;
                if (!target.Available || !p.CollideActors) continue;
                if (target.Brush)
                {
                    if (target.Brush == wall && touched == null) touched = target;
                    continue;
                }
                if (!ActorCollision.IntersectsSpellTarget(ray, target.Pose, p, SpellRadius, limit, out float distance)) continue;
                touched = target;
                limit = distance;
            }
            shot.Position += shot.Direction * limit;
            if (shot.Visual) shot.Visual.position = shot.Position;
            if (touched == null) return blocked;
            if (shot.Type == touched.Data.VulnerableToSpell)
            {
                if(touched.Data.Diffindo!=null) shot.SuppressImpact=!touched.Data.Diffindo.impactFx;
                if (touched.Bump != null) touched.Bump(ray);
                else Hit(touched, shot.LastTime + limit / shot.Speed);
            }
            else if (!touched.Data.InitiallyActive)
                touched.Data.InitiallyActive = true;
            return true;
        }

        private bool LimitAtWall(Ray ray, float radius, ref float distance, out Collider wall)
        {
            wall = null;
            bool blocked = false;
            var contacts = radius > 0f
                ? Physics.SphereCastAll(ray, radius, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                : Physics.RaycastAll(ray, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            foreach (var contact in contacts)
            {
                // Travel may temporarily leave both maps in the same physics scene.
                // Ignore the caster and colliders outside this map's hierarchy.
                if (contact.distance > distance || contact.collider is CharacterController ||
                    !contact.collider.transform.IsChildOf(transform)) continue;
                distance = contact.distance;
                blocked = true;
                wall = contact.collider;
            }
            return blocked;
        }

        private Target PickFromCamera()
        {
            var cameraRay = new Ray(eyes.transform.position, eyes.transform.forward);
            if (!follow) return Pick(cameraRay);
            // SpellCursor traces the view from the camera, then selects actors from CamTarget.
            float reach = follow.StandardDistance + Reach;
            bool blocked = LimitAtWall(cameraRay, 0f, ref reach, out _);
            var end = cameraRay.GetPoint(reach);
            var segment = end - follow.LookAt;
            if (segment.sqrMagnitude < .000001f) return null;
            return Pick(new Ray(follow.LookAt, segment.normalized), segment.magnitude + (blocked ? WallTolerance : 0f));
        }

        private Target Pick(Ray ray) => Pick(ray, Reach);

        private Target Pick(Ray ray, float distance)
        {
            bool blocked = LimitAtWall(ray, 0f, ref distance, out var wall);
            float wallDistance = distance;
            if (blocked) distance += WallTolerance;
            Target closest = null;
            foreach (var target in targets)
            {
                var p = target.Data;
                if (!target.Available || !p.ProjTarget || !p.CollideActors ||
                    !state.CanPlayerCast(p.VulnerableToSpell, state.KnowsSpell(p.VulnerableToSpell))) continue;
                if (target.Brush)
                {
                    if (target.Brush == wall && wallDistance <= distance) { closest = target; distance = wallDistance; }
                    continue;
                }
                var pose = target.Pose;
                if (p.HitJustFromFront && Vector3.Dot(ray.direction, pose.rotation * Vector3.forward) >= 0f)
                    continue;
                if (!ActorCollision.IntersectsSpellTarget(ray, pose, p, 0, distance, out float enter)) continue;
                distance = enter;
                closest = target;
            }
            // MyAutoAim=1 (the User.ini default) was read but never applied anywhere — the exact
            // pixel-ray test above is unforgiving for mouse aim. When it misses, softly snap to the
            // nearest eligible target within a small cone, approximating the original's aim assist.
            if (closest == null && Hp2.Player.PlayerSettings.AutoAim)
            {
                const float coneDegrees = 6f;
                float bestAngle = coneDegrees;
                foreach (var target in targets)
                {
                    var p = target.Data;
                    if (target.Brush || !target.Available || !p.ProjTarget || !p.CollideActors ||
                        !state.CanPlayerCast(p.VulnerableToSpell, state.KnowsSpell(p.VulnerableToSpell))) continue;
                    var pose = target.Pose;
                    if (p.HitJustFromFront && Vector3.Dot(ray.direction, pose.rotation * Vector3.forward) >= 0f) continue;
                    var toTarget = pose.position - ray.origin;
                    float reach = toTarget.magnitude;
                    if (reach > distance || reach < .0001f) continue;
                    float angle = Vector3.Angle(ray.direction, toTarget);
                    if (angle >= bestAngle) continue;
                    bestAngle = angle;
                    closest = target;
                    distance = reach;
                }
            }
            if (closest != null)
                closest.CursorOffset = closest.PaintedMark != null ? closest.PaintedMark() - closest.Position :
                    closest.Gesture.HorizontalGesture ? Vector3.zero : ray.GetPoint(distance) - closest.Position;
            return closest;
        }

        private bool Hit(Target target, double now)
        {
            var p = target.Data;
            if (!p.InitiallyActive || (target.LastHit.HasValue && now - target.LastHit.Value < p.ReTriggerDelay))
                return false;
            if (target.OnHit != null) return target.OnHit(now);
            target.LastHit = now;
            if (p.OnceOnly) target.Spent = true;
            if (!string.IsNullOrEmpty(p.Event) && !p.Event.Equals("None", StringComparison.OrdinalIgnoreCase))
                send(p.Event);
            return true;
        }


    }
}




