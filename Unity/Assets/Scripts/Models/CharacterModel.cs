using System;
using System.Collections.Generic;
using Hp2.Geometry;
using Hp2.Packages;
using Hp2.Preview;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace Hp2.Models
{
    public sealed partial class CharacterModel : MonoBehaviour, Hp2.Player.IMapCheckpoint
    {
        private const int SupportLayer = 2;

        private sealed class Asset
        {
            public SkeletalModel Model;
            public UnrealPackage Package;
            public ModelAnimations Animations;
            public int[] AnimationBones;
            public Mesh Mesh;
            public WorldMaterials Materials;
            public Material[] Slots;
            public int Users;
            public StudioSkin Studio;
            public SchoolWardrobe School;
        }

        private static readonly Dictionary<string,Asset> cache = new Dictionary<string,Asset>(StringComparer.OrdinalIgnoreCase);
        static readonly LinkedList<string> idleModels=new();
        static void Trim(int limit)
        {
            while(idleModels.Count>limit)
            {
                string path=idleModels.First.Value;
                idleModels.RemoveFirst();
                if(cache.TryGetValue(path,out var unused) && unused.Users==0) Free(path,unused);
            }
        }
        private Asset asset;
        private string key;
        private MeshSequence playing;
        private bool looping, holdingPose, holdAtEnd;
        private float elapsed, speed, tweenSeconds, tweenElapsed;
        private Vector3[] tweenPositions;
        private Quaternion[] tweenRotations;
        private Action finished;
        internal event Action<string> AnimationNotify;
        private string scriptedIdle;
        private float scriptedIdleSpeed = 1f;
        private Material[] opaqueSlots, fadingSlots;
        internal bool ExternalPose;
        internal int ShadowRevision, MaterialRevision;
        internal void ShadowSlotsChanged()
        {
            MaterialRevision++;
            ShadowRevision++;
        }
        public float Opacity { get; private set; } = 1f;
        public void SetOpacity(float value)
        {
            if(value!=Opacity) ShadowSlotsChanged();
            Opacity = Mathf.Clamp01(value);
            if (Opacity >= 1f)
            {
                if (fadingSlots == null) return;
                Renderer.sharedMaterials = opaqueSlots;
                ReleaseFadeMaterials();
                return;
            }
            if (fadingSlots == null)
            {
                opaqueSlots = Renderer.sharedMaterials;
                fadingSlots = new Material[opaqueSlots.Length];
                for (int i = 0; i < opaqueSlots.Length; i++)
                {
                    if (!opaqueSlots[i]) continue;
                    var material = fadingSlots[i] = new Material(opaqueSlots[i]);
                    material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                    if (material.GetFloat("_DstBlend") == (float)BlendMode.Zero)
                        material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                    material.SetFloat("_ZWrite", 0);
                    material.renderQueue = (int)RenderQueue.Transparent;
                }
                Renderer.sharedMaterials = fadingSlots;
            }
            foreach (var material in fadingSlots)
                if (material) material.SetFloat("_ActorOpacity", material.HasProperty("_StudioLens") && material.GetFloat("_StudioLens")>.5f ? Opacity*.075f : Opacity);
        }

        private void ReleaseFadeMaterials()
        {
            if (fadingSlots == null) return;
            foreach (var material in fadingSlots)
                if (material) Destroy(material);
            opaqueSlots = fadingSlots = null;
        }
        internal bool AuthoredPlacement;
        internal bool EnableActorShadow;
        [Serializable] private sealed class SavedModel
        {
            public Vector3 position;
            public Quaternion rotation;
            public bool active, visible, grounded, loop, held, holdAtEnd;
            public string sequence, idle;
            public float elapsed, speed, idleSpeed;
            public float npcFallSpeed;
            public float tweenSeconds, tweenElapsed;
            public Vector3[] tweenPositions;
            public Quaternion[] tweenRotations;
            public CutsceneBoneAnimation.SavedChannel[] boneChannels;
        }
        public string CaptureCheckpoint() => AuthoredPlacement ? CaptureVisualState() : null;

        internal string CaptureVisualState()
        {
            var actor=transform.parent;
            var boneAnimation = GetComponent<CutsceneBoneAnimation>();
            var row = new SavedModel {position=actor.localPosition,rotation=actor.localRotation,
                active=actor.gameObject.activeSelf,visible=Renderer.enabled,grounded=sampleFloor,sequence=playing?.Name,
                idle=scriptedIdle,elapsed=elapsed,speed=speed,loop=looping,held=holdingPose,npcFallSpeed=npcFallSpeed,
                holdAtEnd=holdAtEnd,idleSpeed=scriptedIdleSpeed,boneChannels=boneAnimation?.CaptureSavedChannels()};
            if (playing != null && !holdingPose && tweenElapsed < tweenSeconds)
            {
                row.tweenSeconds=tweenSeconds;
                row.tweenElapsed=tweenElapsed;
                row.tweenPositions=tweenPositions;
                row.tweenRotations=tweenRotations;
            }
            return JsonUtility.ToJson(row);
        }
        public void RestoreCheckpoint(string json)
        {
            var row=JsonUtility.FromJson<SavedModel>(json);
            var actor=transform.parent;
            actor.localPosition=row.position;
            actor.localRotation=row.rotation;
            actor.gameObject.SetActive(row.active);
            Renderer.enabled=row.visible;
            sampleFloor=row.grounded;
            ClearNpcSupport();
            npcFallSpeed = UsesGroundMotion && sampleFloor ? Mathf.Max(0f, row.npcFallSpeed) : 0f;
            float fallbackSpeed = string.Equals(row.idle, scriptedIdle, StringComparison.OrdinalIgnoreCase)
                ? scriptedIdleSpeed : 1f;
            scriptedIdle=row.idle;
            scriptedIdleSpeed=row.idleSpeed > 0 ? row.idleSpeed : fallbackSpeed;
            bool advances = row.speed > 0f && !float.IsInfinity(row.speed);
            if (!string.IsNullOrEmpty(row.sequence) &&
                PlaySequence(row.sequence, row.loop, advances ? row.speed : 1f, holdAtEnd: row.holdAtEnd))
            {
                holdingPose=row.held || !advances;
                SeekSequence(row.elapsed);
                if (!holdingPose && row.tweenElapsed >= 0f && row.tweenElapsed < row.tweenSeconds &&
                    !float.IsInfinity(row.tweenSeconds) &&
                    row.tweenPositions?.Length == Bones.Length && row.tweenRotations?.Length == Bones.Length)
                {
                    tweenSeconds=row.tweenSeconds;
                    tweenElapsed=row.tweenElapsed;
                    tweenPositions=row.tweenPositions;
                    tweenRotations=row.tweenRotations;
                    BlendPose(tweenElapsed/tweenSeconds);
                }
            }
            else
            {
                PlaybackVersion++;
                playing = null;
                finished = null;
                elapsed = tweenSeconds = tweenElapsed = 0f;
                speed = 1f;
                looping = holdingPose = holdAtEnd = false;
                ResetBindPose();
            }
            RestoreBoneSequences(row.boneChannels);
        }
        private Vector3 placementOffset;
        private float standingHeight;
        private float placementHalfHeight;
        private bool sampleFloor, floorPlacement, bottomAligned;
        private Transform actorShadow;
        private MeshRenderer actorShadowRenderer;
        private Material actorShadowMaterial;
        private static Mesh actorShadowMesh;
        private static Texture2D actorShadowTexture;
        private static bool actorShadowTextureTried;
        private bool actorShadowLogged;
        internal float StandingHeight => standingHeight;
        // Engine.u defaults for Pawn.MaxStepHeight and ZoneInfo.ZoneGravity.
        private const float NpcStepHeight = 25f * .0254f;
        private const float NpcGravity = 512f * .0254f;
        private const float NpcSkin = .0254f;
        private static readonly RaycastHit[] npcHits = new RaycastHit[32];
        private static readonly RaycastHit[] supportHits = new RaycastHit[16];
        private float npcRadius;
        private Collider npcSupport;
        private Vector3 npcSupportPoint, npcStandingPosition;
        private bool needsNpcSupport, initialNpcPlacement;
        private float retryNpcSupportAt;
        private float npcFallSpeed;
        private float nextNpcGroundTrace;
        private static readonly string npcGroundTrace = Environment.GetEnvironmentVariable("HP2_NPC_GROUND_TRACE");
        private static readonly string npcHeadingTrace = Environment.GetEnvironmentVariable("HP2_NPC_HEADING_TRACE");
        private int npcHeadingFrame = -1;
        private Vector3 npcHeading;
        private float nextNpcHeadingTrace;

        internal bool UsesGroundMotion => npcRadius > 0f;
        internal bool NpcFalling => npcFallSpeed > 0f;

        internal void ConfigureGroundMotion(float radius, bool falling = false)
        {
            if (!bottomAligned || placementHalfHeight <= 0f || radius <= 0f) return;
            npcRadius = Mathf.Clamp(radius, NpcSkin, Mathf.Max(NpcSkin, placementHalfHeight));
            floorPlacement = true;
            sampleFloor = true;
            ClearNpcSupport();
            initialNpcPlacement = !falling;
            if (falling) npcFallSpeed = NpcSkin;
        }

        internal void ConfigureSpawnedGroundMotion(float radius)
        {
            ConfigureGroundMotion(radius);
            if (!UsesGroundMotion) return;
            RefreshNpcSupport();
            if (!npcSupport) BeginNpcPlacementFall(transform.parent.position);
        }

        private void BeginNpcPlacementFall(Vector3 position)
        {
            // Patrol and cutscene points can sit above a short drop. Require a nearby landing
            // so a staging point away from walkable geometry keeps its authored height.
            Vector3 sole = position - Vector3.up * standingHeight;
            if (TryNpcFloor(sole, NpcSkin, standingHeight * 2f + NpcStepHeight, out _))
                npcFallSpeed = NpcSkin;
        }

        private void ClearNpcSupport()
        {
            npcSupport = null;
            needsNpcSupport = UsesGroundMotion;
            initialNpcPlacement = false;
            npcFallSpeed = 0f;
        }

        private static bool TryNpcFloor(Vector3 sole, float rise, float drop, out RaycastHit support, bool fromAbove = false)
        {
            var ray = new Ray(sole + Vector3.up * rise, Vector3.down);
            int count = Physics.RaycastNonAlloc(ray, npcHits, rise + drop,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            var hits = count < npcHits.Length ? npcHits :
                Physics.RaycastAll(ray, rise + drop, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float closest = float.PositiveInfinity;
            support = default;
            for (int i = 0; i < (hits == npcHits ? count : hits.Length); i++)
                ConsiderFloor(hits[i], sole, fromAbove, true, ref support, ref closest);
            int supportCount = Physics.RaycastNonAlloc(ray, supportHits, rise + drop,
                1 << SupportLayer, QueryTriggerInteraction.Collide);
            var propHits = supportHits;
            if (supportCount == supportHits.Length)
            {
                propHits = Physics.RaycastAll(ray, rise + drop, 1 << SupportLayer,
                    QueryTriggerInteraction.Collide);
                supportCount = propHits.Length;
            }
            for (int i = 0; i < supportCount; i++)
                ConsiderFloor(propHits[i], sole, fromAbove, false, ref support, ref closest);
            return support.collider;
        }

        private static void ConsiderFloor(RaycastHit hit, Vector3 sole, bool fromAbove, bool world,
            ref RaycastHit support, ref float closest)
        {
            if (hit.normal.y < .7f || (world ? !WorldGeometry.IsWorldCollision(hit.collider) : !IsPropSupport(hit.collider)))
                return;
            float distance = fromAbove ? hit.distance : Mathf.Abs(hit.point.y - sole.y);
            if (distance >= closest) return;
            closest = distance;
            support = hit;
        }

        private static bool IsPropSupport(Collider collider) =>
            collider && collider.gameObject.layer == SupportLayer &&
            collider.TryGetComponent<PropSupportSurface>(out _);

        // Floor queries used to see only BSP/mover colliders. Furniture in HProp has no
        // collision, so pawns on a bed or a table were pulled down to the floor below it.
        // Static props now publish a trigger surface on the ignored-raycast layer: ordinary
        // movement ignores it, and only these support queries opt in.
        internal static bool TryNearestFloor(Vector3 origin, float distance, out RaycastHit support)
        {
            support = default;
            float closest = float.PositiveInfinity;
            int count = Physics.RaycastNonAlloc(origin, Vector3.down, floorHits, distance,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                ConsiderFloor(floorHits[i], origin, true, true, ref support, ref closest);
            int supportCount = Physics.RaycastNonAlloc(origin, Vector3.down, supportHits, distance,
                1 << SupportLayer, QueryTriggerInteraction.Collide);
            for (int i = 0; i < supportCount; i++)
                ConsiderFloor(supportHits[i], origin, true, false, ref support, ref closest);
            return support.collider;
        }

        internal void AddPropSupportSurface(CharacterController player = null)
        {
            if (!Renderer || !Renderer.sharedMesh) return;
            var node = new GameObject("Support surface");
            node.transform.SetParent(transform, false);
            node.layer = SupportLayer;
            var support = node.AddComponent<MeshCollider>();
            support.sharedMesh = Renderer.sharedMesh;
            support.isTrigger = true;
            support.convex = false;
            node.AddComponent<PropSupportSurface>();
            // CharacterController treats MeshCollider triggers as movement blockers in this
            // player. The surface must stay queryable by floor probes but never stop Harry.
            if (player) Physics.IgnoreCollision(player, support, true);
        }

        private void PutOnNpcFloor(Vector3 position, RaycastHit support)
        {
            position.y = support.point.y + standingHeight;
            transform.parent.position = position;
            npcStandingPosition = position;
            npcSupport = support.collider;
            npcSupportPoint = npcSupport.transform.InverseTransformPoint(support.point);
            needsNpcSupport = false;
            npcFallSpeed = 0f;
        }

        private void RefreshNpcSupport()
        {
            if (NpcFalling) return;
            var actor = transform.parent;
            if (npcSupport && npcSupport.enabled && npcSupport.gameObject.activeInHierarchy &&
                actor.position == npcStandingPosition)
            {
                if (npcSupport.TryGetComponent<MoverBrush>(out _))
                {
                    npcStandingPosition = npcSupport.transform.TransformPoint(npcSupportPoint) + Vector3.up * standingHeight;
                    actor.position = npcStandingPosition;
                }
                return;
            }
            if (!needsNpcSupport && !npcSupport && actor.position == npcStandingPosition &&
                Time.time < retryNpcSupportAt) return;
            npcSupport = null;
            npcStandingPosition = actor.position;
            needsNpcSupport = false;
            retryNpcSupportAt = Time.time + .25f;
            bool initial = initialNpcPlacement;
            bool found = initial ? TryNpcMarkFloor(actor.position, out var support) :
                TryNpcStep(actor.position - Vector3.up * standingHeight, out support);
            initialNpcPlacement = false;
            if (found)
                PutOnNpcFloor(actor.position, support);
            else if (initial)
                BeginNpcPlacementFall(actor.position);
        }

        internal void SetNpcGroundMark(Vector3 position, bool teleport, bool preserveHeight = false)
        {
            transform.parent.position = position;
            var contact = GroundHeight.AtMark(teleport, preserveHeight, TryNpcMarkFloor(position, out var support));
            SetSurfaceContact(contact != MarkContact.KeepHeight);
            ClearNpcSupport();
            if (contact == MarkContact.Stand) PutOnNpcFloor(position, support);
            else if (contact == MarkContact.CheckFall && sampleFloor) BeginNpcPlacementFall(position);
            ReportNpcGround(preserveHeight ? "authored-mark" : teleport ? "teleport" : "fly");
        }

        internal void CheckGroundMark(string pair, Vector3 target, bool teleport)
        {
            if (!UsesGroundMotion)
            {
                Debug.Log($"MARKCHECK {pair} nonwalker");
                return;
            }
            var sole = target - Vector3.up * standingHeight;
            if (!TryNpcFloor(sole, NpcStepHeight, 15f, out var hit))
            {
                Debug.Log($"MARKCHECK {pair} no-floor");
                return;
            }
            var actor = transform.parent;
            var original = actor.position;
            bool contact = sampleFloor;
            SetNpcGroundMark(target, teleport);
            float after = actor.position.y - standingHeight - hit.point.y;
            Debug.Log($"MARKCHECK {pair} before={sole.y-hit.point.y:F3} after={after:F3} grounded={sampleFloor} floor={hit.collider.name}");
            actor.position = original;
            SetSurfaceContact(contact);
            ClearNpcSupport();
            initialNpcPlacement = true;
        }

        private bool TryNpcMarkFloor(Vector3 target, out RaycastHit support)
        {
            // Navigation points and cutscene marks can have a different cylinder height from the pawn.
            Vector3 sole = target - Vector3.up * standingHeight;
            return TryNpcStep(sole, out support) || TryNpcFloor(sole, 2 * NpcStepHeight, 2 * NpcStepHeight, out support);
        }

        internal bool FinishNpcGroundMove(Vector3 target)
        {
            if (!TryNpcMarkFloor(target, out var support)) return false;
            PutOnNpcFloor(target, support);
            return true;
        }

        internal void AdvanceNpcOnGround(Vector3 destination, float distance, bool faceTravel = true)
        {
            RefreshNpcSupport();
            var actor = transform.parent;
            Vector3 start = actor.position;
            Vector3 target = destination;
            destination.y = actor.position.y;
            bool ledge = false;
            RaycastHit wall = default;
            while (distance > .0001f)
            {
                Vector3 current = actor.position;
                Vector3 next = Vector3.MoveTowards(current, destination, Mathf.Min(distance, npcRadius * .5f));
                if (next == current) break;
                distance -= (next - current).magnitude;
                Vector3 sole = next - Vector3.up * standingHeight;
                RaycastHit support = default;
                bool hasSupport = !NpcFalling && TryNpcWalkingFloor(sole, out support);
                if (hasSupport) next.y = support.point.y + standingHeight;
                else if (!NpcFalling)
                {
                    // A downhill route can start a fall before it is close to its next mark.
                    float markMargin = 2f * NpcStepHeight;
                    float drop = Mathf.Clamp(current.y - target.y + markMargin, markMargin, 12f);
                    bool hasLanding = TryNpcFloor(sole, NpcSkin, drop, out _) ||
                        (target.y < current.y - NpcStepHeight && (destination - current).sqrMagnitude < 36f &&
                         TryNpcMarkFloor(target, out _));
                    if (!hasLanding) { ledge = true; break; }
                }
                if (TryNpcWall(current, next, hasSupport, out wall) &&
                    (!hasSupport || !TryNpcSlide(current, next, wall.normal, out next, out support))) break;
                if (hasSupport) PutOnNpcFloor(next, support);
                else
                {
                    npcSupport = null;
                    npcFallSpeed = Mathf.Max(npcFallSpeed, NpcSkin);
                    actor.position = next;
                }
                destination.y = next.y;
            }
            // Face the travel that survived collision, including wall slides. Mover carry was applied above.
            Vector3 heading = actor.position - start;
            heading.y = 0f;
            if (heading.sqrMagnitude > 1e-8f)
            {
                if (faceTravel) actor.rotation = Quaternion.LookRotation(heading);
                if (npcHeadingTrace != null)
                {
                    npcHeading = heading.normalized;
                    npcHeadingFrame = Time.frameCount;
                }
            }
            if (npcGroundTrace != null && Time.time >= nextNpcGroundTrace &&
                ReportNpcGround(ledge ? "ledge" : wall.collider ?
                    $"wall[{wall.collider.name} {wall.normal:F2} {wall.distance:F3}]" : "step"))
                nextNpcGroundTrace = Time.time + .25f;
        }

        private static bool TryNpcStep(Vector3 sole, out RaycastHit support) =>
            TryNpcFloor(sole, NpcSkin, NpcSkin, out support) ||
            TryNpcFloor(sole, NpcStepHeight, NpcStepHeight, out support);

        private static bool TryNpcWalkingFloor(Vector3 sole, out RaycastHit support) =>
            TryNpcFloor(sole, NpcStepHeight, NpcStepHeight, out support, fromAbove: true);

        internal bool ReportNpcGround(string phase)
        {
            var actor = transform.parent;
            if (npcGroundTrace != "*" && !actor.name.Equals(npcGroundTrace, StringComparison.OrdinalIgnoreCase))
                return false;
            float sole = actor.position.y - standingHeight;
            string support = TryNpcFloor(actor.position - Vector3.up * standingHeight, NpcStepHeight, NpcStepHeight, out var hit)
                ? $"{hit.collider.name}@{hit.point.y:F3}" : "none";
            Debug.Log($"NPCGROUND {actor.name} {phase} root={actor.position:F3} sole={sole:F3} support={support} fall={npcFallSpeed:F3}");
            return true;
        }

        private void AdvanceNpcFall()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            var actor = transform.parent;
            Vector3 position = actor.position;
            float distance = (npcFallSpeed + NpcGravity * dt * .5f) * dt;
            npcFallSpeed += NpcGravity * dt;
            if (TryNpcFloor(position - Vector3.up * standingHeight, NpcSkin, distance, out var support))
            {
                PutOnNpcFloor(position, support);
                if (npcGroundTrace != null) ReportNpcGround("land");
            }
            else
                actor.position = position - Vector3.up * distance;
        }

        private bool TryNpcSlide(Vector3 current, Vector3 next, Vector3 normal, out Vector3 slide,
            out RaycastHit support)
        {
            Vector3 horizontal = Vector3.ProjectOnPlane(next - current, Vector3.up);
            Vector3 wall = Vector3.ProjectOnPlane(normal, Vector3.up);
            slide = current + Vector3.ProjectOnPlane(horizontal, wall);
            support = default;
            if ((slide - current).sqrMagnitude < .00000001f ||
                !TryNpcWalkingFloor(slide - Vector3.up * standingHeight, out support)) return false;
            slide.y = support.point.y + standingHeight;
            return !TryNpcWall(current, slide, true, out _);
        }

        private bool TryNpcWall(Vector3 current, Vector3 next, bool stepped, out RaycastHit wall)
        {
            var direction = next - current;
            direction.y = 0f;
            float distance = direction.magnitude;
            wall = default;
            if (distance <= .0001f) return false;
            direction /= distance;
            // Raise the sweep for a step up so the riser does not count as a wall.
            float sweepY = Mathf.Max(current.y, next.y);
            if (stepped)
            {
                Vector3 leadingSole = next + direction * npcRadius;
                leadingSole.y = current.y - standingHeight;
                if (TryNpcFloor(leadingSole, NpcStepHeight, NpcSkin, out var ahead, fromAbove: true))
                    sweepY = Mathf.Max(sweepY, ahead.point.y + standingHeight);
            }
            float extent = Mathf.Max(0f, placementHalfHeight - npcRadius);
            var up = Vector3.up * extent;
            float radius = Mathf.Max(NpcSkin, npcRadius - NpcSkin);
            float rise = sweepY - current.y;
            if (rise > NpcSkin && TryNpcBarrier(current + up, Vector3.zero, radius, Vector3.up, rise, out wall))
                return true;
            current.y = sweepY;
            return TryNpcBarrier(current, up, radius, direction, distance, out wall);
        }

        private static bool ConfirmNpcWall(Vector3 origin, Vector3 direction, float distance, out RaycastHit wall)
        {
            var ray = new Ray(origin, direction);
            int count = Physics.RaycastNonAlloc(ray, npcHits, distance, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);
            var hits = count < npcHits.Length ? npcHits :
                Physics.RaycastAll(ray, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            wall = default;
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < (hits == npcHits ? count : hits.Length); i++)
            {
                var hit = hits[i];
                if (!IsNpcBarrier(hit, direction) || hit.distance >= nearest) continue;
                nearest = hit.distance;
                wall = hit;
            }
            return wall.collider;
        }

        private static bool IsNpcBarrier(RaycastHit hit, Vector3 direction) =>
            hit.normal.y < .7f && Vector3.Dot(direction, hit.normal) < -.01f &&
            WorldGeometry.IsWorldCollision(hit.collider);

        private static bool TryNpcBarrier(Vector3 current, Vector3 up, float radius, Vector3 direction,
            float distance, out RaycastHit obstacle)
        {
            obstacle = default;
            bool sphere = up == Vector3.zero;
            int count = sphere
                ? Physics.SphereCastNonAlloc(current, radius, direction, npcHits, distance,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                : Physics.CapsuleCastNonAlloc(current - up, current + up, radius, direction, npcHits,
                    distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            var hits = npcHits;
            if (count == npcHits.Length)
            {
                hits = sphere
                    ? Physics.SphereCastAll(current, radius, direction, distance,
                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                    : Physics.CapsuleCastAll(current - up, current + up, radius, direction, distance,
                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                count = hits.Length;
            }
            float nearest = float.PositiveInfinity;
            bool overlapsAtStart = false;
            for (int i = 0; i < count; i++)
            {
                var hit = hits[i];
                if (hit.distance >= nearest || !IsNpcBarrier(hit, direction)) continue;
                if (hit.distance <= 0f)
                {
                    overlapsAtStart = true;
                    continue;
                }
                nearest = hit.distance;
                obstacle = hit;
            }
            // A sweep can report an initial overlap with a fabricated normal. Only use it
            // when a ray through the body confirms a face that opposes the intended motion.
            float reach = radius + distance;
            if (overlapsAtStart && (ConfirmNpcWall(current, direction, reach, out var overlap) ||
                (!sphere && (ConfirmNpcWall(current + up, direction, reach, out overlap) ||
                    ConfirmNpcWall(current - up, direction, reach, out overlap)))))
                obstacle = overlap;
            return obstacle.collider;
        }

        internal Vector3 WalkingDestination(Vector3 mark)
        {
            if (!floorPlacement) return mark;
            const float step = 24f * .0254f;
            var origin = new Vector3(mark.x, transform.parent.position.y - standingHeight + step, mark.z);
            if (TryNearestFloor(origin, 2 * step, out var floor))
                mark.y = origin.y - floor.distance + standingHeight;
            return mark;
        }
        private Vector3 lastPlacement;
        private static readonly RaycastHit[] floorHits = new RaycastHit[16];

        internal void SetPlacement(bool alignBottom, float halfHeight, Vector3 prePivot, bool grounded)
        {
            placementHalfHeight = halfHeight;
            settledOffset = 0f;
            float drawScale = transform.parent.localScale.y;
            bottomAligned = alignBottom;
            if (alignBottom) prePivot.y += BottomOffset(halfHeight);
            placementOffset = transform.localPosition + prePivot / drawScale;
            transform.localPosition = placementOffset;
            standingHeight = halfHeight + 2.5f * .0254f;
            floorPlacement = alignBottom && grounded;
            SetSurfaceContact(true);
        }

        private float BottomOffset(float halfHeight)
        {
            var data = wornSkin ? wornSkin.asset.Model : asset.Model;
            float drawScale = wornSkin ? 1.15f : 1f;
            return (data.Origin.Z - data.BoundsMin.Z) * data.Scale.Z * drawScale * transform.parent.localScale.y * .0254f
                - halfHeight - 2.5f * .0254f;
        }

        internal void UseWalkingPlayerCylinder(float halfHeight)
        {
            // WalkTo moves the live player cylinder. A parked Harry mesh can have PHYS_None
            // and no bottom alignment until that cylinder takes over.
            if (!bottomAligned)
            {
                placementOffset.y += BottomOffset(halfHeight) / transform.parent.localScale.y;
                bottomAligned = true;
                transform.localPosition = placementOffset;
            }
            standingHeight = halfHeight + 2.5f * .0254f;
            floorPlacement = true;
            SetSurfaceContact(true);
        }

        // Cutscene player paths resolve the mark to the floor after load. The old load-time
        // settle shift must then be removed, otherwise the lowered actor carries the mesh
        // below the floor by the accumulated settledOffset.
        internal void ResetFloorSettle()
        {
            if (settledOffset == 0f) return;
            placementOffset.y -= settledOffset;
            settledOffset = 0f;
            lastPlacement = Vector3.positiveInfinity;
            transform.localPosition = placementOffset;
        }

        internal void CancelSettle()
        {
            settleFloor = false;
            ResetFloorSettle();
        }

        internal void SetSurfaceContact(bool grounded)
        {
            if (!floorPlacement || grounded == sampleFloor) return;
            sampleFloor = grounded;
            ClearNpcSupport();
            lastPlacement = Vector3.positiveInfinity;
            if (!grounded) transform.localPosition = placementOffset;
        }

        // Some placed pawns are authored a step or more above the only collidable floor
        // (ceremony rows on decorative steps). Settle those once at load without touching
        // actors that already stand on their own platform.
        private bool settleFloor;
        private float settleMinGap, settleMaxGap, settledOffset;
        private int settleFrames;
        internal void SettleToFloor(float minGap, float maxGap, int frames = 4)
        {
            settleFloor = true;
            settleMinGap = minGap;
            settleMaxGap = maxGap;
            settleFrames = frames;
        }
        internal void SnapSoleToFloor(float minGap, float maxGap)
        {
            // The probe below locates the sole as Location - CollisionHeight, which only
            // matches the mesh when bAlignBottom alignment is active. Statically placed
            // props and hoverers render at the authored map pivot (Verification/StairObjectsAudit);
            // snapping them would drag them to the floor on cutscene Teleport.
            if (!bottomAligned) return;
            var actor = transform.parent;
            if (!actor) return;
            float scale = Mathf.Max(.0001f, Mathf.Abs(actor.lossyScale.y));
            // Location is the collision-cylinder centre. bAlignBottom places the mesh sole
            // another 2.5 units below Location - CollisionHeight; standingHeight includes
            // that offset, so the probe and PutOnNpcFloor use the same sole. The mesh itself
            // is shifted by settledOffset, so the next probe must include it.
            float sole = actor.position.y - standingHeight + settledOffset * scale;
            if (probePawns) Debug.Log($"SNAPBEGIN {actor.name} sole={sole:F2} stand={standingHeight:F2}");
            float originY = sole + Mathf.Max(2.5f, maxGap + .5f);
            var origin = new Vector3(actor.position.x, originY, actor.position.z);
            float distance = originY - sole + maxGap + .1f;
            if (!TryNearestFloor(origin, distance, out var floorHit))
            {
                if (probePawns) Debug.Log($"SNAPMISS {actor.name} origin={originY:F2}");
                return;
            }
            float floorY = originY - floorHit.distance;
            float gap = sole - floorY;
            if (probePawns)
                Debug.Log($"SNAPPROBE {actor.name} sole={sole:F2} origin={originY:F2} floor={floorY:F2} gap={gap:F2}");
            if (Mathf.Abs(gap) >= minGap && Mathf.Abs(gap) <= maxGap)
            {
                float shift = -gap;
                transform.position += Vector3.up * shift;
                // FollowSupportingFloor rewrites localPosition from placementOffset; persist the
                // settled sole there so later teleports and floor sampling cannot re-float it.
                float local = shift / scale;
                settledOffset += local;
                placementOffset.y += local;
                lastPlacement = actor.position;
            }
        }

        private GroundHeight groundHeight;
        private Vector3 floorLocal;
        internal bool SmoothSteps { get; set; }
        internal Hp2.Preview.LedgeMount ActiveClimb { get; set; }

        private void FollowSupportingFloor()
        {
            var actor = transform.parent;
            if (actor.position == lastPlacement)
            {
                if (SmoothSteps) transform.localPosition = floorLocal;
                return;
            }
            lastPlacement = actor.position;
            transform.localPosition = floorLocal = AlignedLocalPositionAt(actor.position);
        }

        // Local placement that puts the sole on the supporting floor at the
        // supplied actor position. FollowSupportingFloor uses it for the live
        // actor; LedgeMount uses it to pre-compute the grounded pose while the
        // mount's own feet compensation is still active.
        internal Vector3 AlignedLocalPositionAt(Vector3 actorPosition)
        {
            var parent = transform.parent;
            Vector3 world = parent.TransformPoint(placementOffset);
            // Scripted walking marks specify cylinder centres. Resolve the missing walking
            // physics within a step of the expected sole, leaving authored airborne poses free.
            const float step = 24f * .0254f;
            var sole = actorPosition - Vector3.up * standingHeight;
            var ray = new Ray(sole + Vector3.up * step, Vector3.down);
            if (TryNearestFloor(ray.origin, 2f * step, out var floor))
                world += Vector3.up * (step - floor.distance);
            return parent.InverseTransformPoint(world);
        }
        public bool SetIdle(string sequence)
        {
            if (!PlaySequence(sequence, true)) return false;
            scriptedIdle = playing.Name;
            scriptedIdleSpeed = 1f;
            return true;
        }

        internal bool ApplyPlacedAnimation(string name, bool loop, float? cyclesPerSecond, float normalizedFrame)
        {
            name = ResolveSequence(name);
            if (name == null) return false;
            var sequence = asset.Animations.Sequences[name];
            // Serialized AnimRate expresses normalized cycles per second. Script rates multiply the bank rate.
            float playbackRate = (cyclesPerSecond ?? 0f) * sequence.CycleSeconds;
            bool advancing = playbackRate > 0 && !float.IsInfinity(playbackRate);
            if (!PlaySequence(name, loop, advancing ? playbackRate : 1f)) return false;
            holdingPose = !advancing;
            SeekNormalizedPhase(normalizedFrame);
            if (loop && advancing)
            {
                scriptedIdle = playing.Name;
                scriptedIdleSpeed = speed;
            }
            return true;
        }

        internal void SeekNormalizedPhase(float phase)
        {
            if (playing != null) SeekSequence(Mathf.Clamp01(phase) * playing.CycleSeconds);
            FitTrain();
        }

        public int PlaybackVersion { get; private set; }
        internal float? CutsceneEyeHeight { get; set; }
        internal string ActiveOneShot => looping || holdingPose ? null : playing?.Name;

        internal string PlayingSequence => playing?.Name;
        internal float PlayingNormalizedPhase => playing == null ? 0f : Mathf.Clamp01(elapsed / playing.CycleSeconds);

        internal bool IsPlayingSequence(string name) => playing != null &&
            string.Equals(playing.Name, ResolveSequence(name), StringComparison.OrdinalIgnoreCase);

        internal bool IsLoopingSequence(string name) => looping && !holdingPose && IsPlayingSequence(name);

        internal bool ResumeIdle() => scriptedIdle != null && PlaySequence(scriptedIdle, true, scriptedIdleSpeed);

        internal bool OnSequenceFinished(string sequence, Action completion, bool completeIfHeld = false)
        {
            if (looping || !IsPlayingSequence(sequence)) return false;
            if (holdingPose)
            {
                if (!completeIfHeld || elapsed < playing.EndSeconds) return false;
                completion();
            }
            else finished += completion;
            return true;
        }

        public void FinishSpeechLoop(int version)
        {
            if (PlaybackVersion != version || playing == null || !looping) return;
            elapsed %= playing.CycleSeconds;
            looping = false;
        }
        public Transform[] Bones { get; private set; }
        public bool FacialAnimations { get; set; } = true;
        private bool[] facialBones;
        public SkinnedMeshRenderer Renderer { get; private set; }

        public static CharacterModel Create(UnrealPackage package, PackageExport export, Transform parent)
        {
            var result = new GameObject(export.Name).AddComponent<CharacterModel>();
            result.transform.SetParent(parent, false);
            try { result.Build(package, export); }
            catch { Destroy(result.gameObject); throw; }
            return result;
        }

        // KnowWonder GetMeshCoords reflects skeletal geometry across Unreal Y before RotOrigin.
        // Convert bone frames in that basis too, so attachments retain a proper rotation.
        internal static Vector3 MeshVector(MeshPoint p) => new Vector3(-p.Y, p.Z, p.X);

        internal Bounds WorldPrimitiveBounds()
        {
            var mesh = asset.Model;
            Vector3 a = MeshVector(mesh.BoundsMin) * .0254f;
            Vector3 b = MeshVector(mesh.BoundsMax) * .0254f;
            var bounds = new Bounds(transform.TransformPoint(a), Vector3.zero);
            for (int i = 1; i < 8; i++)
            {
                var corner = new Vector3((i & 1) == 0 ? a.x : b.x,
                    (i & 2) == 0 ? a.y : b.y, (i & 4) == 0 ? a.z : b.z);
                bounds.Encapsulate(transform.TransformPoint(corner));
            }
            return bounds;
        }

        internal static Quaternion MeshRotation(float x, float y, float z, float w) =>
            Quaternion.Inverse(new Quaternion(y, -z, -x, w));

        internal bool TryGetWeaponFrame(out Pose frame)
        {
            frame = default;
            var mesh = asset?.Model;
            if (mesh == null || Bones == null || (uint)mesh.WeaponBone >= (uint)Bones.Length ||
                !Bones[mesh.WeaponBone]) return false;

            Vector3 forward = MeshVector(mesh.WeaponForward);
            Vector3 up = MeshVector(mesh.WeaponUp);
            if (Vector3.Cross(forward, up).sqrMagnitude < 1e-6f) return false;

            var bone = Bones[mesh.WeaponBone];
            frame = new Pose(bone.TransformPoint(MeshVector(mesh.WeaponOrigin) * .0254f),
                bone.rotation * Quaternion.LookRotation(forward, up));
            return true;
        }

        private void Build(UnrealPackage p, PackageExport e)
        {
            bool retain=Hp2.Player.PlayerSettings.Enabled(Hp2.Player.PlayerSettings.Feature.ModelCache);
            if(!retain) Trim(0);
            key = p.Path + "|" + e.Name;
            if (!cache.TryGetValue(key, out asset))
            {
                var model = SkeletalModel.Read(p,e);
                asset = new Asset { Model=model, Package=p, Materials=new WorldMaterials(p) };
                cache.Add(key,asset);
            }
            if(asset.Users==0 && idleModels.Remove(key))
                Debug.Log("PERF model cache reused "+e.Name);
            asset.Users++;
            var data = asset.Model;
            transform.localRotation = Quaternion.Euler(-data.OriginPitch*360f/65536f, data.OriginYaw*360f/65536f, -data.OriginRoll*360f/65536f);
            transform.localScale = new Vector3(data.Scale.Y, data.Scale.Z, data.Scale.X);
            transform.localPosition = transform.localRotation * Vector3.Scale(transform.localScale, -MeshVector(data.Origin)*0.0254f);

            Bones = new Transform[data.Bones.Length];
            facialBones = new bool[Bones.Length];
            var bind = new Matrix4x4[Bones.Length];
            for (int i=0; i<Bones.Length; i++)
            {
                var source = data.Bones[i];
                string boneName = source.Name.ToLowerInvariant();
                facialBones[i] = (i > 0 && facialBones[source.Parent]) || boneName.Contains("mouth") ||
                    boneName.Contains("lip") || boneName.Contains("jaw") || boneName.Contains("eye");
                var bone = new GameObject(source.Name).transform;
                bone.SetParent(i==0 ? transform : Bones[source.Parent], false);
                bone.localPosition = MeshVector(source.Position)*0.0254f;
                // The serialized quaternion maps a parent frame into the bone frame.
                bone.localRotation = MeshRotation(source.Qx, source.Qy, source.Qz, source.Qw);
                Bones[i] = bone;
                bind[i] = bone.worldToLocalMatrix * transform.localToWorldMatrix;
            }
            if (!asset.Mesh)
            {
                CreateMesh(bind,e.Name);
                asset.School=SchoolWardrobe.Load(asset);
            }
            StudentHouse=asset.School?.house ?? -1;
            Renderer = gameObject.AddComponent<SkinnedMeshRenderer>();
            Renderer.sharedMesh = asset.Mesh;
            Renderer.bones = Bones;
            Renderer.rootBone = Bones[0];
            Renderer.sharedMaterials = asset.Slots;
            Renderer.localBounds = asset.Mesh.bounds;
            if(StudentHouse>=0)PrepareTrain();
        }

        private Transform waist,leftAnkle,rightAnkle;
        private Matrix4x4 waistRest;
        private Mesh train;
        private bool pleatedTrain;
        private float legScale;

        // One pair of shared shape keys per uniform. The rear panel hangs
        // from the pelvis, so bending the knee cannot turn the cloth inside out.
        private void PrepareTrain()
        {
            int Joint(string name)=>Array.FindIndex(Bones,t=>t.name.Equals("bip01 "+name,StringComparison.OrdinalIgnoreCase));
            int hip=Joint("Pelvis"),l=Joint("L Foot"),r=Joint("R Foot");
            if(hip<0||l<0||r<0)return;
            waist=Bones[hip];leftAnkle=Bones[l];rightAnkle=Bones[r];
            train=Renderer.sharedMesh;
            pleatedTrain=train.name=="skhermioneMesh";
            waistRest=train.bindposes[hip].inverse;
            legScale=waistRest.m13;
            if(train.blendShapeCount==0)
            {
                var points=train.vertices;
                var weights=train.boneWeights;
                var left=new Vector3[points.Length];
                var right=new Vector3[points.Length];
                var fabric=new bool[points.Length];
                var slots=Renderer.sharedMaterials;
                for(int i=0;i<slots.Length;i++)
                    if(slots[i] && (slots[i].name=="school16_wool.jpg" || slots[i].name=="School/wool" || slots[i].name.StartsWith("School/trim")))
                        foreach(int v in train.GetTriangles(i))fabric[v]=true;
                for(int i=0;i<points.Length;i++)
                {
                    if(!fabric[i])continue;
                    var p=points[i]/legScale;
                    if(!SchoolRig.IsTrain(p.x,p.y,p.z,Bones[weights[i].boneIndex0].name))continue;
                    float back=Mathf.SmoothStep(0,1,(.08f-p.z)/.28f);
                    float low=Mathf.SmoothStep(0,1,(.99f-p.y)/.70f);
                    float side=Mathf.SmoothStep(0,1,(p.x+.28f)/.56f);
                    var sweep=new Vector3(0,.30f*low,-1)*legScale*back*low;
                    // Leave the return at ankle height free to clear the heel.
                    if(pleatedTrain)sweep*=1-.18f*Mathf.SmoothStep(0,1,(p.y-.21f)/.16f);
                    left[i]=sweep*(1-.82f*side);
                    right[i]=sweep*(.18f+.82f*side);
                    if(!pleatedTrain && p.z<-.08f)weights[i]=new BoneWeight{boneIndex0=hip,weight0=1};
                }
                train.boneWeights=weights;
                train.AddBlendShapeFrame("Train L",100,left,null,null);
                train.AddBlendShapeFrame("Train R",100,right,null,null);
            }
            FitTrain();
        }

        private void FitTrain()
        {
            if(!train || Renderer.sharedMesh!=train)return;
            var bind=waistRest*waist.worldToLocalMatrix;
            float Reach(Transform foot)
            {
                var p=bind.MultiplyPoint3x4(foot.position)/legScale;
                float reach=SchoolRig.HemReach(p.z,p.y,studio!=null);
                return pleatedTrain ? SchoolRig.PleatedReach(reach) : reach;
            }
            Renderer.SetBlendShapeWeight(0,100*Reach(leftAnkle));
            Renderer.SetBlendShapeWeight(1,100*Reach(rightAnkle));
        }

        private Material[] harryMaterials;
        private CharacterModel wornSkin;

        // SetNewMesh switches between two meshes bound to skHarryAnims. Keep the live animation
        // skeleton so script completions, bone channels and the attached wand survive the change.
        internal void SetHarrySkin(CharacterModel skin)
        {
            if (wornSkin == skin || !asset.Mesh.name.Equals("skharryMesh", StringComparison.OrdinalIgnoreCase)) return;
            if (harryMaterials == null) harryMaterials = Renderer.sharedMaterials;
            var source = skin ? skin.asset : asset;
            var drawScale = skin ? 1.15f : 1f;
            if (bottomAligned)
            {
                var previous = wornSkin ? wornSkin.asset.Model : asset.Model;
                float oldSole = previous.BoundsMin.Z * previous.Scale.Z * (wornSkin ? 1.15f : 1f);
                float newSole = source.Model.BoundsMin.Z * source.Model.Scale.Z * drawScale;
                placementOffset.y += (oldSole - newSole) * .0254f;
                transform.localPosition = placementOffset;
                lastPlacement = Vector3.positiveInfinity;
            }
            var scale = source.Model.Scale;
            transform.localScale = new Vector3(scale.Y, scale.Z, scale.X) * drawScale;
            Transform[] rig = Bones;
            if (skin)
            {
                var byName = new Dictionary<string, Transform>(StringComparer.OrdinalIgnoreCase);
                foreach (var bone in Bones) byName[bone.name] = bone;
                rig = Array.ConvertAll(skin.Bones, bone => byName[bone.name]);
            }
            ShadowSlotsChanged();
            Renderer.sharedMesh = !skin && studio!=null ? studio.mesh : source.Mesh;
            Renderer.bones = rig;
            Renderer.localBounds = Renderer.sharedMesh.bounds;
            Renderer.sharedMaterials = skin ? source.Slots : harryMaterials;
            wornSkin = skin;
        }

        internal void ApplySkins(Dictionary<int, PlacedModelDefaults.SkinReference> skins,
            Func<PlacedModelDefaults.SkinReference, uint, Material> resolve, byte renderStyle = 1)
        {
            uint actorFlags = renderStyle == 2 ? 2u : renderStyle == 3 ? 4u : renderStyle == 4 ? 0x40u : 0;
            if (skins.Count == 0 && actorFlags == 0) return;
            Material[] slots = null;
            for (int i = 0; i < asset.Model.Materials.Length; i++)
            {
                var part = asset.Model.Materials[i];
                int index = part.TextureSlot;
                bool hasMeshTexture = index >= 0 && index < asset.Model.Textures.Length && asset.Model.Textures[index] != 0;
                PlacedModelDefaults.SkinReference skin;
                if (!(index >= 0 && skins.TryGetValue(index, out skin)) &&
                    !((index == 0 || !hasMeshTexture) && skins.TryGetValue(-1, out skin)))
                {
                    if (hasMeshTexture)
                    {
                        if (actorFlags == 0) continue;
                        if (slots == null) slots = (Material[])asset.Slots.Clone();
                        slots[i] = asset.Materials.MaterialFor(asset.Model.Textures[index], part.Flags | actorFlags);
                        continue;
                    }
                    if (!skins.TryGetValue(-2, out skin))
                    {
                        int last = -1;
                        foreach (var entry in skins) if (entry.Key > last) last = entry.Key;
                        if (last < 0) continue;
                        skin = skins[last];
                    }
                }
                if (slots == null) slots = (Material[])asset.Slots.Clone();
                slots[i] = resolve(skin, part.Flags | actorFlags);
            }
            if (slots != null) { ShadowSlotsChanged(); Renderer.sharedMaterials = slots; }
        }

        private void CreateMesh(Matrix4x4[] bind, string assetName)
        {
            var m = asset.Model;
            var vertices = new Vector3[m.Wedges.Length];
            var uv = new Vector2[m.Wedges.Length];
            for (int i=0; i<m.Wedges.Length; i++)
            {
                var w = m.Wedges[i];
                vertices[i] = MeshVector(m.Points[w.Point])*0.0254f;
                uv[i] = new Vector2(w.U,w.V);
            }
            var faces = new List<int>[m.Materials.Length];
            var slots = new int[m.Materials.Length];
            for (int i=0; i<faces.Length; i++)
            {
                var material = m.Materials[i];
                int texture = material.TextureSlot < 0 || material.TextureSlot >= m.Textures.Length ? 0 : m.Textures[material.TextureSlot];
                slots[i] = asset.Materials.MeshSlot(texture, material.Flags);
                faces[i] = new List<int>();
            }
            foreach (var f in m.Faces)
            {
                var tris = faces[f.Material];
                tris.Add(f.A); tris.Add(f.B); tris.Add(f.C);
            }
            var extraWeights = SnapeHair.Append(assetName, m, ref vertices, ref uv, faces);
            var mesh = new Mesh { name=assetName };
            asset.Mesh = mesh;
            if (vertices.Length > 65535) mesh.indexFormat = IndexFormat.UInt32;
            mesh.vertices = vertices;
            mesh.uv = uv;
            mesh.bindposes = bind;
            mesh.subMeshCount = faces.Length;
            for (int i=0; i<faces.Length; i++) mesh.SetTriangles(faces[i],i,false);
            SetSeamAwareNormals(mesh, vertices);
            mesh.RecalculateBounds();
            AssignWeights(mesh,m,extraWeights);
            var palette = asset.Materials.Materials;
            asset.Slots = new Material[slots.Length];
            for(int i=0; i<slots.Length; i++) asset.Slots[i]=palette[slots[i]];
        }

        // UV seams in the source meshes are represented by coincident points with
        // separate wedge indices (e.g. the two halves of the student cardigan meet
        // at the centre front). RecalculateNormals treats those as hard edges and
        // leaves a bright/dark seam down the chest. Average normals across coincident
        // points when the difference is below 60 degrees, so smooth cloth seams are
        // welded while genuinely sharp edges (armour, hard folds) stay sharp.
        private static void SetSeamAwareNormals(Mesh mesh, Vector3[] vertices)
        {
            mesh.RecalculateNormals();
            var normals = mesh.normals;
            var sums = new Dictionary<(int, int, int), Vector3>();
            var keys = new (int, int, int)[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                var v = vertices[i];
                var key = (Mathf.RoundToInt(v.x * 10000f), Mathf.RoundToInt(v.y * 10000f), Mathf.RoundToInt(v.z * 10000f));
                keys[i] = key;
                sums.TryGetValue(key, out var sum);
                sums[key] = sum + normals[i];
            }
            for (int i = 0; i < vertices.Length; i++)
            {
                var normal = normals[i];
                if (normal.sqrMagnitude < 1e-12f) continue;
                var averaged = sums[keys[i]];
                if (averaged.sqrMagnitude < 1e-12f) continue;
                averaged.Normalize();
                // 60 degrees: smooth cloth/cardigan seams, keep hard edges sharp.
                if (Vector3.Dot(normal.normalized, averaged) >= 0.5f)
                    normals[i] = averaged;
            }
            mesh.normals = normals;
        }

        private static void AssignWeights(Mesh mesh, SkeletalModel model, List<BoneWeight1> extraWeights = null)
        {
            var byPoint = new List<BoneWeight1>[model.Points.Length];
            for (int b=0; b<model.Bones.Length; b++)
            {
                var bone = model.Bones[b];
                for (int j=bone.FirstWeight; j<bone.FirstWeight+bone.WeightCount; j++)
                {
                    var inf = model.Influences[j];
                    if (inf.Weight == 0) continue;
                    var list = byPoint[inf.Point];
                    if (list == null) byPoint[inf.Point] = list = new List<BoneWeight1>();
                    list.Add(new BoneWeight1 { boneIndex=b, weight=inf.Weight/65535f });
                }
            }
            foreach (var list in byPoint)
            {
                if (list == null) continue;
                list.Sort((a,b) => b.weight.CompareTo(a.weight));
                float sum=0;
                foreach(var item in list) sum+=item.weight;
                for(int i=0; i<list.Count; i++)
                {
                    var item=list[i]; item.weight/=sum; list[i]=item;
                }
            }
            int extraCount = extraWeights?.Count ?? 0;
            var weights = new List<BoneWeight1>(model.Wedges.Length + extraCount);
            var count = new byte[model.Wedges.Length + extraCount];
            for (int i=0; i<model.Wedges.Length; i++)
            {
                var group = byPoint[model.Wedges[i].Point];
                if (group == null) { count[i]=1; weights.Add(new BoneWeight1 { boneIndex=0, weight=1f }); }
                else { count[i]=checked((byte)group.Count); weights.AddRange(group); }
            }
            if (extraCount > 0)
            {
                for (int i = 0; i < extraCount; i++)
                {
                    count[model.Wedges.Length + i] = 1;
                    weights.Add(extraWeights[i]);
                }
            }
            using (var counts=new NativeArray<byte>(count,Allocator.Temp))
            using (var values=new NativeArray<BoneWeight1>(weights.ToArray(),Allocator.Temp))
                mesh.SetBoneWeights(counts,values);
        }

        private void LoadAnimations()
        {
            if (asset.Animations != null) return;
            var p = asset.Package;
            asset.Animations = ModelAnimations.Read(p, p.Exports[asset.Model.Animation - 1]);
            var meshBones = new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
            for (int i=0; i<asset.Model.Bones.Length; i++) meshBones[asset.Model.Bones[i].Name]=i;
            asset.AnimationBones = new int[asset.Animations.Bones.Length];
            for(int i=0; i<asset.AnimationBones.Length; i++)
            {
                int index;
                asset.AnimationBones[i] = meshBones.TryGetValue(asset.Animations.Bones[i], out index) ? index : -1;
            }
        }

        // Pawn.StringToAnimName accepts script aliases such as "fidget3" or
        // "talkbothhands" for bank sequences "fidget_3"/"talk_bothhands".
private string ResolveSequence(string name)
{
            if (String.IsNullOrEmpty(name) || name.Equals("None", StringComparison.OrdinalIgnoreCase) ||
                asset.Model.Animation <= 0) return null;
            LoadAnimations();
            if (asset.Animations.Sequences.ContainsKey(name)) return name;
            string compact = name.Replace("_", "");
string match = null;
 string query = compact;
 for (int pass = 0; pass < 2 && match == null; pass++)
 {
 if (pass == 1)
 {
 // The original scripts misspell fidget_* as "Figet_2" in GiveMeKids.int.
 // Keep the normal alias lookup first; only retry that known typo.
 if (query.StartsWith("figet", StringComparison.OrdinalIgnoreCase))
 query = "fidget" + query.Substring(5);
 else
 break;
 }
 foreach (var candidate in asset.Animations.Sequences.Keys)
 {
 if (!String.Equals(candidate.Replace("_", ""), query, StringComparison.OrdinalIgnoreCase)) continue;
 if (match != null) return null; // ambiguous alias: keep the original name
 match = candidate;
 }
 }
 return match;
}

        public bool HasSequence(string name)
        {
            var resolved = ResolveSequence(name);
            if (resolved == null) return false;
            var sequence = asset.Animations.Sequences[resolved];
            return sequence.CanSample;
        }

        internal float SequenceDuration(string name, bool loop = false)
        {
            name = ResolveSequence(name);
            if (name == null) return 0;
            var sequence = asset.Animations.Sequences[name];
            return sequence.CanSample ? (loop ? sequence.CycleSeconds : sequence.EndSeconds) : 0;
        }

        public bool PlaySequence(string name, bool loop = false, float playbackRate = 1f, float tween = 0f,
            Action onFinished = null, bool holdAtEnd = false)
        {
            if (!(playbackRate > 0) || float.IsInfinity(playbackRate) ||
                (name = ResolveSequence(name)) == null) return false;
            var sequence = asset.Animations.Sequences[name];
            if (!sequence.CanSample) return false;
            PlaybackVersion++;
            tweenSeconds=Mathf.Max(0,tween);
            tweenElapsed=0;
            if (tweenSeconds > 0)
            {
                if (tweenPositions == null) { tweenPositions=new Vector3[Bones.Length]; tweenRotations=new Quaternion[Bones.Length]; }
                for(int i=0; i<Bones.Length; i++) { tweenPositions[i]=Bones[i].localPosition; tweenRotations[i]=Bones[i].localRotation; }
            }
            finished=onFinished;
            ResetBindPose();
            playing=sequence; looping=loop; speed=playbackRate; elapsed=0; holdingPose=false;
            this.holdAtEnd=holdAtEnd;
            SampleSequence(0);
            if (tweenSeconds>0) BlendPose(0);
            FitTrain();
            return true;
        }

        private void ResetBindPose()
        {
            ShadowRevision++;
            for(int i=0; i<Bones.Length; i++)
            {
                var b=asset.Model.Bones[i];
                Bones[i].localPosition=MeshVector(b.Position)*0.0254f;
                Bones[i].localRotation=MeshRotation(b.Qx, b.Qy, b.Qz, b.Qw);
            }
        }

        private void LateUpdate()
        {
            if (npcHeadingFrame == Time.frameCount && Time.time >= nextNpcHeadingTrace &&
                (npcHeadingTrace == "*" || transform.parent.name.Equals(npcHeadingTrace, StringComparison.OrdinalIgnoreCase)))
            {
                var forward = Vector3.ProjectOnPlane(transform.parent.forward, Vector3.up).normalized;
                Debug.Log($"NPCHEADING {transform.parent.name} dot={Vector3.Dot(npcHeading, forward):F3} frame={Time.frameCount}");
                nextNpcHeadingTrace = Time.time + .25f;
            }
            if (settleFloor && Time.frameCount > 1)
            {
                if (settleFrames-- > 0) SnapSoleToFloor(settleMinGap, settleMaxGap);
                else settleFloor = false;
            }
            if (sampleFloor)
            {
                if (UsesGroundMotion)
                {
                    if (NpcFalling) AdvanceNpcFall();
                    else RefreshNpcSupport();
                }
                else FollowSupportingFloor();
            }
            if (UsesGroundMotion || SmoothSteps)
            {
                if (UsesGroundMotion && sampleFloor) transform.localPosition = placementOffset;
                var position = transform.position;
                position.y = groundHeight.Follow(position.y, Time.deltaTime, sampleFloor && !NpcFalling);
                if (sampleFloor) transform.position = position;
            }
            UpdateActorShadow();
            if (auditScenes) AuditPlacement();
            ProbePawnPlacement();
            // The feet tween and pose must consume the same time, even on the
            // frame which starts Idle or when scripted input pauses for a shot.
            if (playing != null && !holdingPose) AdvancePlayback(ActiveClimb?.PlaybackDelta ?? Time.deltaTime, true);
            ActiveClimb?.AlignPose();
            FitTrain();
        }

        private static readonly bool auditScenes =
            System.Environment.GetEnvironmentVariable("HP2_SCENE_AUDIT") == "1";
        private float nextAudit;
        private Vector3 previousAudit;
        private int auditSamples;

        private void AuditPlacement()
        {
            if (!AuthoredPlacement || !Renderer || !Renderer.enabled || Renderer.forceRenderingOff || Time.time < nextAudit) return;
            var actor = transform.parent;
            var pos = actor.position;
            var delta = Vector3.ProjectOnPlane(pos - previousAudit, Vector3.up);
            bool walk = sampleFloor && !NpcFalling && (UsesGroundMotion || floorPlacement);
            float dot = auditSamples > 0 && walk && delta.magnitude > .04f && delta.magnitude < 1.8f
                ? Vector3.Dot(delta.normalized, actor.forward) : 1f;
            nextAudit = Time.time + .2f;
            bool stationary = auditSamples > 0 && (pos - previousAudit).sqrMagnitude < .0001f;
            previousAudit = pos;
            auditSamples++;
            if (auditSamples > 1 && !walk && !UsesGroundMotion && stationary) return;
            if (auditSamples > 1 && stationary && auditSamples % 5 != 0) return;
            var sole = pos - Vector3.up * (standingHeight - settledOffset * actor.lossyScale.y);
            sole.y += transform.position.y - actor.TransformPoint(placementOffset).y;
            string gap = (walk || UsesGroundMotion) && TryNpcFloor(sole, .35f, 12f, out var hit)
                ? (sole.y - hit.point.y).ToString("F3") : "na";
            if (UsesGroundMotion && stationary)
            {
                probeMeshUnscaled ??= new Mesh { hideFlags = HideFlags.HideAndDontSave };
                Renderer.BakeMesh(probeMeshUnscaled, false);
                var matrix = Renderer.transform.localToWorldMatrix;
                float bottom = float.PositiveInfinity;
                foreach (var vertex in probeMeshUnscaled.vertices)
                    bottom = Mathf.Min(bottom, matrix.MultiplyPoint3x4(vertex).y);
                if (TryNpcFloor(sole, .35f, 12f, out var surface))
                    Debug.Log($"SOLE {actor.name} frame={Time.frameCount} grounded={sampleFloor} gap={gap} mesh={bottom-surface.point.y:F3} clip={playing?.Name}");
            }
            Debug.Log($"STAGE {actor.name} frame={Time.frameCount} pos={pos:F3} yaw={actor.eulerAngles.y:F1} walk={walk} still={stationary} gap={gap} dot={dot:F3} clip={playing?.Name}");
        }

        private static readonly bool probePawns =
            System.Environment.GetEnvironmentVariable("HP2_PAWN_PROBE") != null;
        private static readonly bool probeDetail =
            System.Environment.GetEnvironmentVariable("HP2_PAWN_DETAIL") != null;
        private static Mesh probeMesh, probeMeshUnscaled;
        private static bool sideShotDone;
        private bool dropApplied;
        private static readonly RaycastHit[] detailHits = new RaycastHit[64];

        private void ProbePawnPlacement()
        {
            if (!probePawns || !Renderer) return;
            var actor = transform.parent;
            if (!actor) return;
            bool harry = actor.name.Equals("Harry1", StringComparison.OrdinalIgnoreCase);
            bool hermione = actor.name.StartsWith("Hermione", StringComparison.OrdinalIgnoreCase);
            if (hermione ? Time.frameCount % 60 != 0 :
                Time.frameCount != 120 && !(harry && Time.frameCount % 600 == 0)) return;
            probeMesh ??= new Mesh { hideFlags = HideFlags.HideAndDontSave };
            Renderer.BakeMesh(probeMesh, true);
            float baked = probeMesh.bounds.min.y;
            float bottom = Renderer.transform.TransformPoint(probeMesh.bounds.min).y;
            string floor = "none";
            if (Physics.Raycast(new Vector3(actor.position.x, bottom + 3f, actor.position.z), Vector3.down, out var hit, 12f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                floor = $"{hit.point.y:F3} {hit.collider.name}";
            string feet = "";
            if (Bones != null)
                foreach (var bone in Bones)
                {
                    string n = bone.name.ToLowerInvariant();
                    if (n.Contains("foot") || n.Contains("toe") || n.Contains("ankle"))
                        feet += $" {bone.name}={bone.position.y:F3}";
                }
            Debug.Log($"PAWNFLOOR {actor.name} pos={actor.position.ToString("F2")} baked={baked:F3} bottom={bottom:F3} rb={Renderer.bounds.min.y:F3} floor={floor}{feet}");
            if (probeDetail && (hermione || harry)) ProbeDetail(actor);
        }

        // Diagnostic: report the true skinned bottom (bounds corner is unreliable when the
        // renderer transform is rotated/scaled), the per-material minima, and every collider
        // under each foot, so a visual gap can be traced to mesh, placement or floor.
        private void ProbeDetail(Transform actor)
        {
            var data = wornSkin ? wornSkin.asset.Model : asset.Model;
            var rendererTransform = Renderer.transform;
            float bottomOffset = BottomOffset(placementHalfHeight);
            Debug.Log($"PAWNDETAIL {actor.name} pos={actor.position.ToString("F3")} rot={actor.eulerAngles.ToString("F1")} " +
                $"modelPos={transform.localPosition.ToString("F3")} rendererPos={rendererTransform.position.ToString("F3")} " +
                $"localScale={transform.localScale.ToString("F3")} lossyScale={transform.lossyScale.ToString("F3")} " +
                $"originZ={data.Origin.Z:F3} boundsMinZ={data.BoundsMin.Z:F3} scaleZ={data.Scale.Z:F3} " +
                $"ch={placementHalfHeight:F3} bottomOffset={bottomOffset:F3} placementOffsetY={placementOffset.y:F3} " +
                $"settledOffset={settledOffset:F3} standingHeight={standingHeight:F3} sampleFloor={sampleFloor} " +
                $"bottomAligned={bottomAligned} rbMin={Renderer.bounds.min.y:F3} localBounds={Renderer.localBounds.ToString("F3")}");

            probeMeshUnscaled ??= new Mesh { hideFlags = HideFlags.HideAndDontSave };
            Renderer.BakeMesh(probeMeshUnscaled, false);
            var vertices = probeMeshUnscaled.vertices;
            var matrix = rendererTransform.localToWorldMatrix;
            float min = float.PositiveInfinity;
            Vector3 minLocal = Vector3.zero;
            for (int i = 0; i < vertices.Length; i++)
            {
                float y = matrix.MultiplyPoint3x4(vertices[i]).y;
                if (y >= min) continue;
                min = y;
                minLocal = vertices[i];
            }
            var mesh = probeMeshUnscaled;
            var materials = Renderer.sharedMaterials;
            for (int slot = 0; slot < mesh.subMeshCount; slot++)
            {
                float slotMin = float.PositiveInfinity;
                Vector3 slotLocal = Vector3.zero;
                var indices = mesh.GetTriangles(slot);
                for (int i = 0; i < indices.Length; i++)
                {
                    var v = vertices[indices[i]];
                    float y = matrix.MultiplyPoint3x4(v).y;
                    if (y >= slotMin) continue;
                    slotMin = y;
                    slotLocal = v;
                }
                string material = slot < materials.Length && materials[slot] ? materials[slot].name : "null";
                if (slotMin < float.PositiveInfinity)
                    Debug.Log($"PAWNMESH {actor.name} slot={slot} material={material} minWorld={slotMin:F3} " +
                        $"minLocal={slotLocal.ToString("F3")} verts={indices.Length}");
            }
            Camera camera = null;
            foreach (var candidate in Camera.allCameras)
                if (candidate && candidate.enabled && candidate.gameObject.activeInHierarchy &&
                    candidate.targetTexture == null && (!camera || candidate.depth > camera.depth)) camera = candidate;
            Vector3 worldMin = matrix.MultiplyPoint3x4(minLocal);
            Vector3 screen = camera ? camera.WorldToScreenPoint(worldMin) : Vector3.zero;
            if (Bones != null)
                foreach (var bone in Bones)
                {
                    string bn = bone.name.ToLowerInvariant();
                    if (!bn.EndsWith(" toe0") && !bn.EndsWith(" foot")) continue;
                    float regionMin = float.PositiveInfinity;
                    Vector3 regionPoint = Vector3.zero;
                    for (int i = 0; i < vertices.Length; i++)
                    {
                        Vector3 world = matrix.MultiplyPoint3x4(vertices[i]);
                        float dx = world.x - bone.position.x, dz = world.z - bone.position.z;
                        if (dx * dx + dz * dz > .15f * .15f || world.y >= regionMin) continue;
                        regionMin = world.y;
                        regionPoint = world;
                    }
                    Debug.Log($"PAWNFOOT {actor.name} bone={bone.name} boneY={bone.position.y:F3} " +
                        $"rot={bone.eulerAngles.ToString("F1")} regionMin={regionMin:F3} " +
                        $"at={regionPoint.ToString("F3")}");
                }
            string under = "none";
            if (Physics.Raycast(new Vector3(worldMin.x, worldMin.y + 2f, worldMin.z), Vector3.down, out var minHit, 6f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                Vector3 underScreen = camera ? camera.WorldToScreenPoint(minHit.point) : Vector3.zero;
                under = $"y={minHit.point.y:F3} {minHit.collider.name} screen={underScreen.ToString("F1")}";
            }
            Debug.Log($"PAWNMESHMIN {actor.name} world={worldMin.ToString("F3")} " +
                $"local={minLocal.ToString("F3")} screen={screen.ToString("F1")} floorUnder={under} " +
                (camera ? $"cam={camera.name} pos={camera.transform.position.ToString("F2")} " +
                    $"fov={camera.fieldOfView:F1} pixelH={camera.pixelHeight}" : "cam=none"));

            string shotPath = System.Environment.GetEnvironmentVariable("HP2_PAWN_SHOT");
            bool atRest = Vector3.Distance(new Vector3(actor.position.x, 0f, actor.position.z),
                new Vector3(-22.36f, 0f, -17.91f)) < .25f;
            string dropText = System.Environment.GetEnvironmentVariable("HP2_PAWN_DROP");
            if (!dropApplied && atRest && !string.IsNullOrEmpty(dropText) &&
                float.TryParse(dropText, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out float drop) && !float.IsNaN(drop))
            {
                dropApplied = true;
                actor.position += Vector3.up * drop;
                lastPlacement = actor.position;
                transform.localPosition = placementOffset;
                Debug.Log($"PAWNDROP {actor.name} drop={drop:F3} pos={actor.position.ToString("F3")}");
            }
            if (!string.IsNullOrEmpty(shotPath) && !sideShotDone && camera && atRest)
            {
                sideShotDone = true;
                var probe = new GameObject("Pawn probe camera");
                probe.transform.SetParent(actor, false);
                var side = probe.AddComponent<Camera>();
                side.CopyFrom(camera);
                Vector3 eye = worldMin + new Vector3(1.1f, .45f, 1.1f);
                probe.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(worldMin - eye));
                side.fieldOfView = 34f;
                side.nearClipPlane = .01f;
                side.clearFlags = CameraClearFlags.SolidColor;
                side.backgroundColor = new Color(.1f, .1f, .1f, 1f);
                Hp2.Player.CampaignPlayer.WriteCameraFrame(side, shotPath);
                Destroy(probe);
            }

            if (Bones == null) return;
            foreach (var bone in Bones)
            {
                string n = bone.name.ToLowerInvariant();
                if (!n.EndsWith(" toe0") && !n.EndsWith(" foot")) continue;
                var origin = new Vector3(bone.position.x, actor.position.y + 1.5f, bone.position.z);
                int count = Physics.RaycastNonAlloc(new Ray(origin, Vector3.down), detailHits, 8f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                var order = new int[count];
                for (int i = 0; i < count; i++) order[i] = i;
                Array.Sort(order, (a, b) => detailHits[a].distance.CompareTo(detailHits[b].distance));
                string hits = "";
                for (int k = 0; k < count; k++)
                {
                    var h = detailHits[order[k]];
                    Vector3 projected = camera ? camera.WorldToScreenPoint(h.point) : Vector3.zero;
                    hits += $" [{h.collider.name} layer={h.collider.gameObject.layer} y={h.point.y:F3} " +
                        $"d={h.distance:F3} n={h.normal.ToString("F2")} screen={projected.ToString("F0")}]";
                }
                Debug.Log($"PAWNRAY {actor.name} bone={bone.name} origin={origin.ToString("F3")} count={count}{hits}");
            }
        }

        // The original pawns spawn an Engine.ActorShadow decal (ShadowT). The port had no
        // such shadow, so grounded characters read as floating even when their skinned sole
        // is below the floor. This restores a small ground blob under visible pawns.
        private void UpdateActorShadow()
        {
            // Only humanoid pawns get the ground shadow; pickups such as jellybeans are
            // Pawn subclasses too but their collision height is tiny.
            if (!EnableActorShadow || placementHalfHeight < .45f || !sampleFloor ||
                !Renderer || !Renderer.enabled || Opacity <= .01f)
            {
                if (actorShadowRenderer) actorShadowRenderer.enabled = false;
                return;
            }
            var actor = transform.parent;
            if (!actor) { if (actorShadowRenderer) actorShadowRenderer.enabled = false; return; }
            CreateActorShadow();
            if (!actorShadowRenderer) return;
            float start = actor.position.y + Mathf.Max(1f, standingHeight) + .5f;
            var origin = new Vector3(actor.position.x, start, actor.position.z);
            if (!TryNearestFloor(origin, Mathf.Abs(start) + 5f, out var hit))
            {
                actorShadowRenderer.enabled = false;
                return;
            }
            float sole = actor.position.y - standingHeight;
            float gap = Mathf.Max(0f, sole - hit.point.y);
            if (gap > 1.3f)
            {
                actorShadowRenderer.enabled = false;
                return;
            }
            float fade = Mathf.Clamp01(1f - Mathf.Max(0f, gap - .08f) / 1.2f);
            float alpha = .65f * fade * Mathf.Clamp01(Opacity);
            if (alpha <= .01f) { actorShadowRenderer.enabled = false; return; }
            actorShadowRenderer.enabled = true;
            actorShadow.position = hit.point + hit.normal * .012f;
            actorShadow.rotation = Quaternion.FromToRotation(Vector3.up, hit.normal);
            float radius = Mathf.Max(.32f, placementHalfHeight * .58f);
            actorShadow.localScale = new Vector3(radius * 2f, 1f, radius * 1.55f);
            actorShadowMaterial.SetFloat("_Alpha", alpha);
            if (probeDetail && !actorShadowLogged)
            {
                actorShadowLogged = true;
                Debug.Log($"ACTORSHADOW {actor.name} point={hit.point.ToString("F3")} gap={gap:F3} " +
                    $"alpha={alpha:F3} scale={actorShadow.localScale.ToString("F3")} " +
                    $"tex={(actorShadowMaterial.mainTexture ? actorShadowMaterial.mainTexture.name : "null")}");
            }
        }

        private void CreateActorShadow()
        {
            if (actorShadow) return;
            var shader = Resources.Load<Shader>("Hp2ActorShadow");
            if (!shader)
            {
                Debug.LogWarning("Actor shadow shader missing");
                return;
            }
            if (!actorShadowMesh)
            {
                actorShadowMesh = new Mesh { name = "Actor shadow quad", hideFlags = HideFlags.HideAndDontSave };
                actorShadowMesh.vertices = new[]
                {
                    new Vector3(-.5f, 0f, -.5f), new Vector3(.5f, 0f, -.5f),
                    new Vector3(-.5f, 0f, .5f), new Vector3(.5f, 0f, .5f)
                };
                actorShadowMesh.uv = new[]
                {
                    new Vector2(0f, 0f), new Vector2(1f, 0f),
                    new Vector2(0f, 1f), new Vector2(1f, 1f)
                };
                actorShadowMesh.triangles = new[] { 0, 2, 1, 2, 3, 1 };
                actorShadowMesh.RecalculateNormals();
                actorShadowMesh.RecalculateBounds();
                // A zero-height AABB can be rejected by frustum culling; give the flat quad
                // a tiny vertical extent without changing its rendered geometry.
                actorShadowMesh.bounds = new Bounds(new Vector3(0f, .01f, 0f), new Vector3(1f, .02f, 1f));
            }
            var parent = transform.parent ? transform.parent.parent : null;
            var host = new GameObject("Actor shadow " + (transform.parent ? transform.parent.name : name));
            host.transform.SetParent(parent, false);
            host.AddComponent<MeshFilter>().sharedMesh = actorShadowMesh;
            actorShadowRenderer = host.AddComponent<MeshRenderer>();
            actorShadowMaterial = new Material(shader);
            actorShadowMaterial.mainTexture = ActorShadowTexture();
            actorShadowMaterial.SetFloat("_Alpha", .65f);
            actorShadowRenderer.sharedMaterial = actorShadowMaterial;
            actorShadowRenderer.shadowCastingMode = ShadowCastingMode.Off;
            actorShadowRenderer.receiveShadows = false;
            actorShadowRenderer.lightProbeUsage = LightProbeUsage.Off;
            actorShadowRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            actorShadow = host.transform;
        }

        private static Texture2D ActorShadowTexture()
        {
            if (actorShadowTextureTried) return actorShadowTexture;
            actorShadowTextureTried = true;
            // Engine.ShadowT is an opaque grey decal (black centre, grey fringe), not an
            // alpha texture. The original renderer modulates it onto the floor; in the port
            // a soft alpha blob with a solid core reads much better under characters.
            const int size = 64;
            actorShadowTexture = new Texture2D(size, size, TextureFormat.RGBA32, true)
            {
                name = "Actor shadow", wrapMode = TextureWrapMode.Clamp
            };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + .5f) / size * 2f - 1f;
                    float dy = (y + .5f) / size * 2f - 1f;
                    float distance = Mathf.Sqrt(dx * dx + dy * dy);
                    // Solid core out to 75% radius, soft rim after that.
                    float alpha = Mathf.Clamp01((1f - distance) / .25f);
                    alpha = alpha * alpha * (3f - 2f * alpha);
                    pixels[y * size + x] = new Color32(0, 0, 0, (byte)(alpha * 255f));
                }
            actorShadowTexture.SetPixels32(pixels);
            actorShadowTexture.Apply(true, true);
            return actorShadowTexture;
        }

        public void AdvancePlayback(float delta) => AdvancePlayback(delta, false);

        private void AdvancePlayback(float delta, bool emitNotifies)
        {
            if (playing == null || holdingPose || delta < 0) return;
            if (tweenElapsed < tweenSeconds)
            {
                float blendTime=Mathf.Min(delta,tweenSeconds-tweenElapsed);
                tweenElapsed+=blendTime;
                delta-=blendTime;
                SampleSequence(0);
                BlendPose(tweenElapsed/tweenSeconds);
                if (tweenElapsed<tweenSeconds) return;
            }
            float previous = elapsed;
            float next = previous + delta * speed;
            SeekSequence(next);
            if (emitNotifies && AnimationNotify != null && playing.Notifications != null && next > previous)
            {
                int advanceVersion = PlaybackVersion;
                EmitAnimationNotifies(previous, next);
                if (PlaybackVersion != advanceVersion) return;
            }
            if (!looping && elapsed >= playing.EndSeconds)
            {
                holdingPose=true;
                int completedVersion = PlaybackVersion;
                var complete=finished;
                finished=null;
                complete?.Invoke();
                if (PlaybackVersion == completedVersion && !holdAtEnd) ResumeIdle();
            }
        }

        private void EmitAnimationNotifies(float previous, float next)
        {
            if (float.IsInfinity(next)) return;
            var sequence = playing;
            if (!looping) next = Mathf.Min(next, sequence.EndSeconds);
            float cycle = sequence.CycleSeconds;
            foreach (var notify in sequence.Notifications)
            {
                if (string.IsNullOrEmpty(notify.Function) || !(notify.Phase >= 0f && notify.Phase <= 1f)) continue;
                float time = notify.Phase * cycle;
                if (looping && time <= previous) time += cycle;
                if (time <= previous || time > next) continue;
                int version = PlaybackVersion;
                AnimationNotify?.Invoke(notify.Function);
                if (PlaybackVersion != version) return;
            }
        }

        private void SeekSequence(float seconds)
        {
            if (float.IsNaN(seconds) || float.IsInfinity(seconds)) seconds = 0;
            elapsed = looping ? Mathf.Max(0, seconds) % playing.CycleSeconds : Mathf.Clamp(seconds, 0, playing.EndSeconds);
            SampleSequence(playing.TrackSeconds(playing.FrameAt(elapsed, looping)));
        }

        private void BlendPose(float t)
        {
            ShadowRevision++;
            for(int i=0; i<Bones.Length; i++)
            {
                Bones[i].localPosition = Vector3.Lerp(tweenPositions[i],Bones[i].localPosition,t);
                Bones[i].localRotation = Quaternion.Slerp(tweenRotations[i],Bones[i].localRotation,t);
            }
        }

        private void SampleSequence(float seconds)
        {
            ShadowRevision++;
            var animations=asset.Animations;
            foreach(var track in playing.Tracks)
            {
                int index=asset.AnimationBones[track.Bone];
                if (index<0 || track.Count==0) continue;
                if (!FacialAnimations && facialBones[index]) continue;
                int lower,upper; float blend;
                animations.Keys(track,seconds,playing.TrackTime,out lower,out upper,out blend);
                var from=MeshVector(animations.Position(track,lower));
                var to=MeshVector(animations.Position(track,upper));
                Bones[index].localPosition = Vector3.Lerp(from,to,blend)*0.0254f;
                Bones[index].localRotation = Quaternion.Slerp(RotationKey(animations,track,lower),
                    RotationKey(animations,track,upper),blend);
            }
        }

        private static Quaternion RotationKey(ModelAnimations animations,MeshTrack track,int frame)
        {
            float x,y,z,w;
            animations.Rotation(track,frame,out x,out y,out z,out w);
            return MeshRotation(x, y, z, w);
        }

        private void OnDisable()
        {
            if (actorShadowRenderer) actorShadowRenderer.enabled = false;
        }

        private void OnDestroy()
        {
            ReleaseFadeMaterials();
            if (actorShadow)
            {
                Destroy(actorShadow.gameObject);
                actorShadow = null;
                actorShadowRenderer = null;
            }
            if (actorShadowMaterial) Destroy(actorShadowMaterial);
            actorShadowMaterial = null;
            if (asset == null || --asset.Users != 0) return;
            if(Hp2.Player.PlayerSettings.Enabled(Hp2.Player.PlayerSettings.Feature.ModelCache))
            {
                idleModels.AddLast(key);
                Trim(24);
                Hp2.Player.PerfStats.Hit(Hp2.Player.PlayerSettings.Feature.ModelCache);
                return;
            }
            Free(key,asset);
        }
        static void Free(string key,Asset asset)
        {
            cache.Remove(key);
            asset.School?.Release();
            asset.Studio?.Dispose();
            asset.Materials.Dispose();
            if (asset.Mesh) Destroy(asset.Mesh);
        }
    }

    // Marker for the trigger-only mesh collider that exposes a static prop's top surface
    // to character floor queries without changing normal movement, spells or pickups.
    public sealed class PropSupportSurface : MonoBehaviour
    {
    }
}
