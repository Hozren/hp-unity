using System;
using System.Collections.Generic;
using System.IO;
using Hp2.Actors;
using Hp2.Geometry;
using Hp2.Music;
using Hp2.Packages;
using Hp2.Models;
using Hp2.Spells;
using UnityEngine;

namespace Hp2.Preview
{
    // Movers move themselves and carry the rider from their own Update; run the
    // player's input simulation after them so every frame applies world motion
    // first and player motion second, in a fixed order.
    [DefaultExecutionOrder(100)]
    public sealed class PreviewMovement : MonoBehaviour
    {
        private CharacterController controller;
        private StandardFollowCamera follow;
        private PlayableHarryVisual visual;
        private LedgeMount mount;
        private float verticalSpeed;
        private bool knockedAirborne;
        private Vector3 groundVelocity, additionalRailAcceleration;
        internal PeevesEncounter RailPeeves { get; set; }
        internal void QueueRailAcceleration(Vector3 value) => additionalRailAcceleration = value;
        internal float AragogRunMultiplier { get; set; } = 1f;
        internal float AragogStickyGroundSpeed { get; set; }
        internal SpellInteraction SwordCaster { get; set; }
        private float speed, airSpeed, jumpVelocity, groundJumpSpeed, acceleration, airControl, terminalVelocity, maxStepHeight;
        private bool ordinaryJump, checkingMountContact;
        private bool suppressHeldInput;
        private RaycastHit mountWall;
        private readonly HashSet<SpikyPlantBehavior> plantContacts = new HashSet<SpikyPlantBehavior>();
        private readonly RaycastHit[] stepDownHits = new RaycastHit[32];
        internal bool IsMounting => mount?.Active == true;
        internal bool MixingPotion { get; set; }
        internal bool PickingIngredient { get; set; }
        internal VendorInteractions Vendors { get; set; }
        internal bool NpcAlarm { get; set; }
        private int ectoplasmContacts;
        private float ectoplasmSpeed;
        private bool ectoplasmSlowdownReleased;
        private bool? restoredEctoplasmSlowdownReleased;

        internal bool EctoplasmSlowdownReleased => ectoplasmContacts > 0 &&
            (restoredEctoplasmSlowdownReleased ?? ectoplasmSlowdownReleased);

        internal void RestoreEctoplasmSlowdownReleased(bool released) =>
            restoredEctoplasmSlowdownReleased = released;

        internal void ReleaseEctoplasmSlowdown()
        {
            restoredEctoplasmSlowdownReleased = null;
            ectoplasmSlowdownReleased = ectoplasmContacts > 0;
        }

        internal void EctoplasmContact(bool touching)
        {
            ectoplasmContacts = Mathf.Max(0, ectoplasmContacts + (touching ? 1 : -1));
            if (ectoplasmContacts == 0) ectoplasmSlowdownReleased = false;
            if (!visual) visual = GetComponent<PlayableHarryVisual>();
            if (visual) visual.SetEctoplasm(ectoplasmContacts > 0);
        }
        public bool ReplayInput { get; set; }
        internal SpongifyPads SpongifyPads;
        internal bool SpongifyExtendedAim { get; private set; }
        private bool spongifyAirborne;
        private float spongifyGravity;
        private readonly RaycastHit[] spongifyProbeHits = new RaycastHit[16];
        private float reportedSpongifyControl;
        private bool measuringFall, noFallingDamage;
        private float fallStartY, fallPeakY, fallTime;
        private sealed class FallProtection
        {
            internal ActorProperties Volume;
            internal bool Touching;
        }
        private readonly List<FallProtection> fallProtection = new List<FallProtection>();
        private float fallProtectionTime;
        private AudioSource spongifyFootstep;
        private MapSoundEffects mapSounds;
        private string jumpEmote;
        private Collider landingWorldCollider;
        private UnrealPackage landingSoundMap;
        private SurfaceTextures landingTextures;

        private static float Read(UnrealPackage package, PackageExport type, string name)
        {
            if (type == null || !TaggedDefaults.TryFloat(package, type, name, out var value))
                throw new InvalidDataException("Missing player setting " + name);
            return value;
        }

        public void Initialize(CharacterController character, Transform cameraTransform, UnrealPackage map, Collider worldCollider)
        {
            controller = character;
            landingWorldCollider = worldCollider;
            landingSoundMap = map;
            const float metres = .0254f;
            string system = Path.Combine(Directory.GetParent(Path.GetDirectoryName(map.Path)).FullName, "System");
            var game = UnrealPackage.Open(Path.Combine(system, "hgame.u"));
            var engine = UnrealPackage.Open(Path.Combine(system, "Engine.u"));
            var harry = Array.Find(game.Exports, e => e.ClassIndex == 0 && e.Name.Equals("harry", StringComparison.OrdinalIgnoreCase));
            var pawn = Array.Find(engine.Exports, e => e.ClassIndex == 0 && e.Name.Equals("Pawn", StringComparison.OrdinalIgnoreCase));
            controller.height = 2f * metres * Read(game, harry, "CollisionHeight");
            controller.radius = metres * Read(game, harry, "CollisionRadius");
            controller.stepOffset = maxStepHeight = metres * Read(engine, pawn, "MaxStepHeight");
            // Unity's 8 cm default skin dwarfs the platform-contact tolerance at
            // this scale: the controller parks anywhere inside that band (frame
            // rate jitter while riding movers) and mount sweeps trip on geometry
            // the real body never touches. minMoveDistance would silently drop
            // slow movers' per-frame carry steps, sliding them out from under
            // the rider near the eased ends of each segment.
            controller.skinWidth = .02f;
            controller.minMoveDistance = 0f;
            float mountHeight = metres * Read(game, harry, "MaxMountHeight");
            mount = new LedgeMount(controller, mountHeight);
            Debug.Log("MOUNT limit=" + mountHeight);
            follow=cameraTransform.gameObject.AddComponent<StandardFollowCamera>();
            follow.Initialize(game,transform,worldCollider);
            speed = metres * Read(game, harry, "GroundSpeed");
            airSpeed = TaggedDefaults.TryFloat(game, harry, "AirSpeed", out float air) ? metres * air : speed;
            if (airSpeed <= 0f) airSpeed = speed;
            terminalVelocity = TaggedDefaults.TryFloat(game, harry, "ZoneTerminalVelocity", out float terminal) ? metres * terminal : 63.5f;
            if (terminalVelocity <= 0f) terminalVelocity = 63.5f;
            ectoplasmSpeed = TaggedDefaults.TryFloat(game, harry, "GroundEctoSpeed", out float stickySpeed) ? metres * stickySpeed : speed;
            jumpVelocity = metres * Read(game, harry, "JumpZ");
            groundJumpSpeed = metres * Read(game, harry, "GroundJumpSpeed");
            acceleration = metres * Read(game, harry, "AccelRate");
            airControl = Read(game, harry, "AirControl");
            var placedHarry = Array.Find(map.Exports, actor => map.ClassName(actor).Equals("Harry", StringComparison.OrdinalIgnoreCase));
            if (placedHarry == null || !TaggedDefaults.TryBool(map, placedHarry, "bNoFallingDamage", out noFallingDamage))
                TaggedDefaults.TryBool(game, harry, "bNoFallingDamage", out noFallingDamage);
            foreach (var actor in LevelActors.InLevel(map))
            {
                if (map.ClassName(actor) != "NoFallingDamageTrigger") continue;
                var volume = new MapLightSettings(map).Read(actor);
                if (volume.InitiallyActive && volume.CollideActors)
                    fallProtection.Add(new FallProtection { Volume = volume });
            }
            jumpEmote = FindJumpEmote(map, placedHarry) ?? FindJumpEmote(game, harry)
                ?? FindJumpEmote(engine, pawn);
        }

        private static string FindJumpEmote(UnrealPackage package, PackageExport actor)
        {
            if (actor == null || !TaggedDefaults.TryObject(package, actor, "JumpSound", out int index) || index >= 0) return null;
            var item = package.Imports[-index - 1];
            string key = item.Name;
            for (int reference = item.OuterIndex; reference < 0;)
            {
                var parent = package.Imports[-reference - 1];
                if (parent.OuterIndex == 0)
                    return parent.Name.Equals("HPSounds", StringComparison.OrdinalIgnoreCase) ? key : null;
                key = parent.Name + "." + key;
                reference = parent.OuterIndex;
            }
            return null;
        }

        private void Update()
        {
            if (controller == null || ReplayInput || Hp2.Player.CampaignPauseMenu.BlocksGameplayInput) return;
            bool look = UpdateMouseCapture();
            bool drink = !MixingPotion && !PickingIngredient && !NpcAlarm && controller.isGrounded && (!follow || !follow.Dueling)
                && (Input.GetKeyDown(KeyCode.Q) || Input.GetKeyDown(KeyCode.Space))
                && GetComponentInParent<MapSavePoints>()?.TryDrinkPotion() == true;
            ApplyInput(new Vector2(Input.GetAxisRaw("Horizontal"),Input.GetAxisRaw("Vertical")),
                !drink && (Input.GetButtonDown("Jump") || Input.GetKeyDown(KeyCode.LeftControl) || Input.GetKeyDown(KeyCode.RightControl)),look ? Input.GetAxisRaw("Mouse X") * Hp2.Player.CampaignFrontEnd.MouseGain : 0f,
                look ? Input.GetAxisRaw("Mouse Y") * Hp2.Player.CampaignFrontEnd.MouseGain * (Hp2.Player.CampaignFrontEnd.InvertMouse ? -1f : 1f) : 0f,Time.deltaTime);
        }

        internal static bool UpdateMouseCapture()
        {
            if (!Application.isFocused)
            {
                if (Cursor.lockState == CursorLockMode.Locked) Cursor.lockState = CursorLockMode.None;
                return false;
            }
#if UNITY_EDITOR || UNITY_WEBGL
            // Browsers require a gesture for pointer lock. In the Editor, allow Escape to release the Game view.
            if (Input.GetKeyDown(KeyCode.Escape)) Cursor.lockState = CursorLockMode.None;
            else if (Input.GetMouseButtonDown(0)) Cursor.lockState = CursorLockMode.Locked;
#else
            if (Cursor.lockState != CursorLockMode.Locked) Cursor.lockState = CursorLockMode.Locked;
#endif
            return Cursor.lockState == CursorLockMode.Locked;
        }

        public void ApplyInput(Vector2 axes, bool jump, float mouseX, float mouseY, float dt)
        {
            if (!isActiveAndEnabled || MixingPotion || PickingIngredient || NpcAlarm) return;
            if (mount != null && mount.Active)
            {
                mount.Advance(dt);
                if (axes.sqrMagnitude <= .0001f && !jump) suppressHeldInput = false;
                return;
            }
            if (!ReplayInput && follow && SwordCaster && SwordCaster.TryReadWandLook(out float baseY))
            {
                axes.y = 0f;
                follow.ApplyWandKeyboardPitch(baseY, dt);
            }
            // PlayerWalking sets the destination before BaseCam adds the frame's mouse input.
            if (follow && axes.y != 0f && !spongifyAirborne && (!SwordCaster || !SwordCaster.WandAimActive) &&
                (!visual || !visual.UsingSword))
                follow.RecenterWhileMoving();
            if (ReplayInput || Cursor.lockState == CursorLockMode.Locked)
            {
                follow.MouseLook(mouseX,mouseY);
                transform.rotation=Quaternion.Euler(0f,follow.OrbitYaw,0f);
            }

            Simulate(axes,jump,dt);
        }

        private int lastPlatformContact = -2;
        private Vector3 platformVelocity;

        internal static bool TryGetPlatformContact(CharacterController rider, MeshCollider surface, out Vector3 position)
        {
            position = default;
            if (!surface || !rider || !rider.enabled ||
                (rider.TryGetComponent<PreviewMovement>(out var movement) &&
                    (movement.verticalSpeed > 0f || movement.mount?.Active == true)))
                return false;
            // Sample the whole foot area instead of the capsule axis alone: on a
            // step edge the axis can hang over the void while the feet are still
            // supported, and a missed contact lets the mover slide out from
            // under the rider before the next catch slams him back.
            float spread = rider.radius * .6f;
            float reach = rider.height * .5f + rider.skinWidth + .05f;
            Vector3 origin = rider.transform.TransformPoint(rider.center);
            for (int i = 0; i < contactOffsets.Length; i++)
            {
                var ray = new Ray(origin + rider.transform.TransformVector(contactOffsets[i] * spread), Vector3.down);
                if (surface.Raycast(ray, out var hit, reach) && hit.normal.y > 0f)
                {
                    position = rider.transform.position;
                    return true;
                }
            }
            return false;
        }

        private static readonly Vector3[] contactOffsets =
            { Vector3.zero, Vector3.right, Vector3.left, Vector3.forward, Vector3.back };

        internal static void CarryOnPlatform(CharacterController rider, Vector3 displacement)
        {
            if (rider.TryGetComponent<PreviewMovement>(out var movement) && movement.verticalSpeed <= 0f)
            {
                // Accumulate within the frame: several movers can carry the same
                // rider, and a jump must inherit all of their motion, not the
                // displacement of whichever mover happened to write last.
                if (movement.lastPlatformContact != Time.frameCount) movement.platformVelocity = Vector3.zero;
                movement.lastPlatformContact = Time.frameCount;
                movement.platformVelocity += Time.deltaTime > 0f ? displacement / Time.deltaTime : Vector3.zero;
            }
            MoveController(rider, displacement, movement ? movement.SwordCaster : null);
        }

        // UE2's physWalking keeps a pawn in walking physics while a walkable floor
        // remains within MaxStepHeight below it. A CharacterController only moves
        // along the requested displacement (isGrounded reflects the last Move),
        // so on every descending stair it becomes airborne for a few frames.
        // Follow the floor down within one step to keep the walking state instead.
        private bool TryStepDown(out float distance)
        {
            distance = 0f;
            if (!controller || !controller.enabled || maxStepHeight <= 0f) return false;
            const float lift = .02f;
            float spread = controller.radius * .6f;
            float maxDistance = maxStepHeight + lift + .01f;
            float minNormalY = Mathf.Cos(controller.slopeLimit * Mathf.Deg2Rad);
            Vector3 bottom = transform.position + controller.center -
                Vector3.up * (controller.height * .5f - lift);
            float best = float.PositiveInfinity;
            for (int i = 0; i < contactOffsets.Length; i++)
            {
                Vector3 origin = bottom + transform.TransformVector(contactOffsets[i] * spread);
                int count = Physics.RaycastNonAlloc(origin, Vector3.down, stepDownHits, maxDistance,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                for (int j = 0; j < count; j++)
                {
                    var hit = stepDownHits[j];
                    // A surface at or above the capsule's own bottom is an overhang
                    // beside the feet, not a step to descend to: picking it as the
                    // nearest hit would hide the real tread under another sample.
                    if (hit.collider == controller || hit.collider.transform.IsChildOf(transform) ||
                        hit.distance <= lift || hit.normal.y < minNormalY || hit.distance >= best) continue;
                    if (!WorldGeometry.IsWorldCollision(hit.collider) &&
                        !(hit.collider is MeshCollider && hit.collider.GetComponent<MoverBrush>())) continue;
                    best = hit.distance;
                }
            }
            if (!(best < float.PositiveInfinity)) return false;
            float snap = best - lift;
            if (snap <= 0f) return false;
            MoveController(controller, Vector3.down * (snap + controller.skinWidth), SwordCaster);
            distance = snap;
            return true;
        }

        private static CollisionFlags MoveController(CharacterController body, Vector3 displacement, SpellInteraction caster)
        {
            Vector3 start = caster ? body.transform.TransformPoint(body.center) : Vector3.zero;
            CollisionFlags flags = body.Move(displacement);
            if (body && caster && caster.isActiveAndEnabled)
                caster.CheckHarrySpellTriggerMovement(start, body.transform.TransformPoint(body.center), displacement, flags);
            return flags;
        }

        private void OnControllerColliderHit(ControllerColliderHit contact)
        {
            Vendors?.Contact(contact.collider);
            if (contact.collider.TryGetComponent<PlayerOnlyBlocker>(out _) &&
                contact.collider.GetComponentInParent<SpikyPlantBehavior>() is { } plant)
            {
                if (plant.CanBump) plantContacts.Add(plant);
                return;
            }
            if (contact.collider.TryGetComponent<MoverBrush>(out var brush) &&
                brush.transform.parent.TryGetComponent<ToggleMover>(out var mover))
                mover.PlayerBumped();
            if (!checkingMountContact || !mount.TryGetWall(contact, groundVelocity, out var wall))
                return;
            if (!mountWall.collider || Vector3.Dot(groundVelocity, wall.normal) < Vector3.Dot(groundVelocity, mountWall.normal))
                mountWall = wall;
        }

        public void Simulate(Vector2 input,bool jump,float delta)
        {
            if(!controller || delta<=0f) return;
            if (suppressHeldInput)
            {
                // An auto-mount starts from a held movement key. Carrying that
                // key through the climb makes Harry run straight off a narrow
                // ledge; wait for a fresh press instead.
                if (input.sqrMagnitude <= .0001f) suppressHeldInput = false;
                else
                {
                    input = Vector2.zero;
                    jump = false;
                }
            }
            if (restoredEctoplasmSlowdownReleased.HasValue)
            {
                // The wand and blobs restore separately. Resolve the saved speed
                // after the blobs have rebuilt the contact count.
                ectoplasmSlowdownReleased = EctoplasmSlowdownReleased;
                restoredEctoplasmSlowdownReleased = null;
            }
            fallProtectionTime = Mathf.Max(0f, fallProtectionTime - delta);
            bool bounced = StartQueuedBounce();
            Vector3 horizontal=transform.right*input.x+transform.forward*input.y;
            Vector3 railAcceleration = additionalRailAcceleration;
            additionalRailAcceleration = Vector3.zero;
            if (railAcceleration != Vector3.zero)
                horizontal = Vector3.ClampMagnitude(horizontal + railAcceleration / acceleration, 1f);
            bool platformContact = Time.frameCount - lastPlatformContact <= 1;
            bool grounded = !bounced && (controller.isGrounded || platformContact) && verticalSpeed <= 0f;
            bool jumpPressed = grounded && jump && (!follow || !follow.Dueling);
            bool jumped = jumpPressed && ectoplasmContacts == 0;
            bool runningJump = jumped && groundVelocity.sqrMagnitude > .0001f;
            if (grounded) ordinaryJump = jumped;
            if (grounded && verticalSpeed <= 0f)
            {
                if (jumped)
                {
                    groundVelocity = Vector3.ClampMagnitude(groundVelocity, groundJumpSpeed);
                    verticalSpeed = jumpVelocity;
                    if (platformContact)
                    {
                        groundVelocity += new Vector3(platformVelocity.x, 0f, platformVelocity.z);
                        verticalSpeed += platformVelocity.y;
                        lastPlatformContact = -2;
                        platformVelocity = Vector3.zero;
                    }
                }
                else verticalSpeed = -2f;
            }
            bool walking = grounded && !jumped;
            if (!walking) RecordFall(transform.position.y, delta);
            controller.stepOffset = walking ? maxStepHeight : 0f;
            float gravity = spongifyAirborne ? spongifyGravity : -13.0048f;
            float startVerticalSpeed = verticalSpeed;
            verticalSpeed = Mathf.Max(verticalSpeed + gravity * delta, -terminalVelocity);
            float moveSpeed = ectoplasmContacts > 0 && !ectoplasmSlowdownReleased ? ectoplasmSpeed :
                (ordinaryJump ? groundJumpSpeed : (walking ? speed : airSpeed) * AragogRunMultiplier);
            if (walking && ectoplasmContacts == 0 && AragogStickyGroundSpeed > 0f) moveSpeed = AragogStickyGroundSpeed;
            if (walking && SwordCaster) moveSpeed *= SwordCaster.SwordGroundMultiplier;
            Vector3 horizontalMove;
            if (spongifyAirborne)
            {
                Vector3 before = groundVelocity;
                groundVelocity = AccelerateSpongifyFlight(before, horizontal, delta);
                horizontalMove = (before + groundVelocity) * .5f;
            }
            else
            {
                if ((!knockedAirborne && walking) || horizontal.sqrMagnitude > 0f)
                    groundVelocity = Vector3.MoveTowards(groundVelocity, Vector3.ClampMagnitude(horizontal, 1f) * moveSpeed,
                        acceleration * (!knockedAirborne && walking ? 1f : airControl) * delta);
                horizontalMove = groundVelocity;
            }
            mountWall = default;
            checkingMountContact = mount != null && groundVelocity.sqrMagnitude > .0001f;
            Vector3 start = transform.position;
            Vector3 railContactStart = RailPeeves ? controller.transform.TransformPoint(controller.center) : Vector3.zero;
            var collision = MoveController(controller,
                (horizontalMove + Vector3.up * (.5f * (startVerticalSpeed + verticalSpeed))) * delta, SwordCaster);
            if (RailPeeves) RailPeeves.CheckHarryRailTouch(railContactStart);
            if (railAcceleration != Vector3.zero && PeevesEncounter.TraceRailTouch)
                Debug.Log(FormattableString.Invariant($"PEEVES RAIL INPUT frame={Time.frameCount} delta={delta:F6} accel={railAcceleration:F5} request={horizontal:F5} moved={(transform.position - start):F5} walking={walking}"));
            checkingMountContact = false;
            controller.stepOffset = maxStepHeight;
            if (walking && !spongifyAirborne && verticalSpeed <= 0f && !controller.isGrounded)
                TryStepDown(out _);
            if (spongifyAirborne && (collision & CollisionFlags.Sides) != 0)
            {
                Vector3 displacement = transform.position - start;
                groundVelocity = new Vector3(displacement.x, 0f, displacement.z) / delta;
            }
            if (SpongifyPads) SpongifyPads.UpdateContacts(controller);
            UpdateFallProtection();
            // Process plant contacts after the controller move, when the blocker can be disabled safely.
            foreach (var plant in plantContacts)
                if (plant && plant.BumpByHarry())
                {
                    groundVelocity = Vector3.zero;
                    verticalSpeed = 0f;
                    mountWall = default;
                }
            plantContacts.Clear();
            if (verticalSpeed > 0f && (collision & CollisionFlags.Above) != 0) verticalSpeed = 0f;
            if (!walking && verticalSpeed <= 0 && (collision & CollisionFlags.Below) != 0)
            {
                if (LandFromFall(input, delta)) return;
            }
            else if (walking && controller.isGrounded) measuringFall = false;
            if (knockedAirborne && verticalSpeed <= 0 && (collision & CollisionFlags.Below) != 0) knockedAirborne = false;
            if(!visual) visual=GetComponent<PlayableHarryVisual>();
            if (mountWall.collider && mount.TryBegin(mountWall, visual, !walking))
            {
                suppressHeldInput = true;
                SwordCaster?.ReleaseHorklumpCarry("mount", cancelPickup: true);
                if (follow) follow.FaceMount(transform.eulerAngles.y);
                groundVelocity = Vector3.zero;
                verticalSpeed = 0;
                ordinaryJump = knockedAirborne = false;
                ResetSpongifyFlight();
                return;
            }
            if (visual && !spongifyAirborne)
                visual.Move(input, controller.isGrounded, jumped, runningJump, jumpPressed && !jumped, delta);
        }

        private Vector3 AccelerateSpongifyFlight(Vector3 previous, Vector3 input, float delta)
        {
            if (input.sqrMagnitude == 0f) return previous;
            const float unit = .0254f;
            const float blockedControl = .05f;
            float control = airControl;
            if (control > .15f && SpongifySteeringBlocked((previous + input.normalized * (acceleration * control)) * delta))
                control = blockedControl;

            float previousSpeed = previous.magnitude;
            float groundSpeed = ectoplasmContacts > 0 ? ectoplasmSpeed : speed;
            float inputAcceleration = acceleration * control;
            float speedLimit = 0f;
            if (previousSpeed < 10f * unit)
                inputAcceleration += (10f * unit - previousSpeed) / delta;
            else if (previousSpeed >= groundSpeed)
            {
                // physFalling either reduces acceleration or preserves the incoming horizontal speed bound.
                if (control <= blockedControl) inputAcceleration = unit;
                else speedLimit = previousSpeed;
            }

            if (ReplayInput && reportedSpongifyControl != control)
            {
                reportedSpongifyControl = control;
                Debug.Log($"Spongify steering control={control:F2} speed={previousSpeed:F3} " +
                    $"acceleration={inputAcceleration:F3} bound={speedLimit:F3} position={transform.position:F3}");
            }

            Vector3 requested = Vector3.ClampMagnitude(input, 1f) * acceleration;
            Vector3 next = previous + Vector3.ClampMagnitude(requested, inputAcceleration) * delta;
            return speedLimit > 0f ? Vector3.ClampMagnitude(next, speedLimit) : next;
        }

        private bool SpongifySteeringBlocked(Vector3 displacement)
        {
            float distance = displacement.magnitude;
            if (distance <= 0f) return false;
            Bounds bounds = controller.bounds;
            Vector3 direction = displacement / distance;
            var hits = spongifyProbeHits;
            // The native extent probe accepts level BSP and movers, and excludes pawns and touch volumes.
            int count = Physics.BoxCastNonAlloc(bounds.center, bounds.extents, direction, hits, Quaternion.identity,
                distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (count == hits.Length)
            {
                hits = Physics.BoxCastAll(bounds.center, bounds.extents, direction, Quaternion.identity,
                    distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                count = hits.Length;
            }
            for (int i = 0; i < count; i++)
            {
                var hit = hits[i];
                // Unity reports initial overlaps at zero distance with no valid contact point.
                if (hit.distance > 0f && hit.collider.transform.IsChildOf(transform.parent) &&
                    (WorldGeometry.IsWorldCollision(hit.collider) ||
                    hit.collider is MeshCollider && hit.collider.GetComponent<MoverBrush>())) return true;
            }
            return false;
        }

        private void RecordFall(float height, float delta)
        {
            if (!measuringFall)
            {
                measuringFall = true;
                fallStartY = fallPeakY = height;
                fallTime = 0f;
            }
            fallPeakY = Mathf.Max(fallPeakY, height);
            fallTime += delta;
        }

        private void UpdateFallProtection()
        {
            foreach (var trigger in fallProtection)
            {
                bool touching = TriggerVolume.Overlaps(trigger.Volume, controller.bounds.center,
                    controller.radius, controller.height * .5f);
                // NoFallingDamageTrigger.Activate runs on entry and grants one second.
                if (touching && !trigger.Touching) fallProtectionTime = 1f;
                trigger.Touching = touching;
            }
        }

        private bool LandFromFall(Vector2 input, float delta)
        {
            bool fromSpongify = spongifyAirborne;
            if (fromSpongify)
            {
                groundVelocity = Vector3.ClampMagnitude(groundVelocity, speed);
                SpongifyExtendedAim = false;
            }
            spongifyAirborne = false;
            bool landingOnPad = SpongifyPads && SpongifyPads.QueueLanding();
            if (landingOnPad) SpongifyExtendedAim = true;
            if (fromSpongify || landingOnPad)
            {
                PlaySpongifyLandingFeedback();
                if (visual) visual.Move(input, true, false, false, false, delta);
            }
            if (!fromSpongify && !(SpongifyPads && SpongifyPads.HasQueuedBounce) &&
                !noFallingDamage && fallProtectionTime <= 0f && measuringFall)
            {
                float drop = (fallPeakY - transform.position.y) / .0254f;
                int rawDamage = drop <= 512f ? 0 : drop < 544f ? 20 : drop < 576f ? 30 :
                    drop < 768f ? 50 : drop < 1024f ? 100 : drop < 1536f ? 200 : 99999;
                if (rawDamage > 0) GetComponentInParent<MapSavePoints>()?.Hurt(rawDamage);
            }
            measuringFall = false;
            if (!landingOnPad && !fromSpongify) return false;
            knockedAirborne = false;
            ordinaryJump = false;
            return true;
        }

        private bool StartQueuedBounce()
        {
            if (!SpongifyPads || !SpongifyPads.CanConsumeBounce) return false;
            if (!visual) visual = GetComponent<PlayableHarryVisual>();
            if (controller.isGrounded && ectoplasmContacts == 0 && (!follow || !follow.Dueling))
                PlaySpongifyJumpEmote();
            if (!SpongifyPads.ConsumeBounce(out var launch, out spongifyGravity)) return false;
            spongifyAirborne = true;
            reportedSpongifyControl = -1f;
            verticalSpeed = launch.y;
            groundVelocity = new Vector3(launch.x, 0f, launch.z);
            if (visual) visual.Spongify();
            if (follow) follow.SpongifyPitch();
            return true;
        }

        private void PlaySpongifyLandingFeedback()
        {
            if (!visual) visual = GetComponent<PlayableHarryVisual>();
            if (!mapSounds) mapSounds = GetComponentInParent<MapSoundEffects>();
            if (!mapSounds) return;
            if (!spongifyFootstep) spongifyFootstep = CreateSpongifyAudioSource(1000f);
            float gain = fallTime < 1f ? .3f * fallTime : .3f + (fallTime - 1f) * 1.4f;
            if (transform.position.y < fallStartY - 40f * .0254f) gain *= 2f;
            int texture = LandingTexture();
            landingTextures ??= new SurfaceTextures(landingSoundMap);
            string surface = landingTextures.ReadFootstep(texture) switch
            {
                SurfaceTextures.Footstep.Rug or SurfaceTextures.Footstep.Cloud or SurfaceTextures.Footstep.Grass => "rug",
                SurfaceTextures.Footstep.Wet => "wet",
                SurfaceTextures.Footstep.Metal => "metal",
                _ => "stone"
            };
            string landingCue = "FootSteps.HAR_landing_" + surface;
            bool played = mapSounds.PlayAt(spongifyFootstep, landingCue, gain, .9f);
            if (ReplayInput)
                Debug.Log($"Spongify landing cue={landingCue} texture={landingSoundMap.ObjectName(texture)} " +
                    $"gain={gain:F3} played={played} position={transform.position:F3}");
            if (visual && visual.Model && visual.Model.Renderer.enabled)
            {
                int sample = UnityEngine.Random.Range(0, 5);
                string cue = SpongifyGoyle ? "Har_Emotes.PC_AsG_Adv7aSlyth_24" +
                    (sample == 0 ? "" : ((char)('a' + sample - 1)).ToString()) : "Har_Emotes.landing" + (sample + 1);
                PlaySpongifyVoice(cue, 2f);
            }
        }

        private int LandingTexture()
        {
            // TraceTexture uses the level-BSP trace flag and starts at Harry's centre.
            var ray = new Ray(controller.bounds.center, Vector3.down);
            return landingWorldCollider && landingWorldCollider.Raycast(ray, out var hit, 128f * .0254f) &&
                WorldGeometry.TryGetCollisionTriangle(hit, out var triangle) ? triangle.Texture : 0;
        }

        private bool SpongifyGoyle => GetComponentInParent<MapPreview>()?.State?.IsGoyle
            ?? (visual && visual.GoyleAppearance);

        private void PlaySpongifyJumpEmote()
        {
            if (SpongifyGoyle)
            {
                int sample = UnityEngine.Random.Range(0, 3);
                PlaySpongifyVoice("Har_Emotes.PC_AsG_Emote_20" +
                    (sample == 0 ? "" : ((char)('a' + sample - 1)).ToString()), 2f);
            }
            else if (!string.IsNullOrEmpty(jumpEmote)) PlaySpongifyVoice(jumpEmote, 1.5f, 1200f);
        }

        private void PlaySpongifyVoice(string cue, float gain, float radius = 1600f)
        {
            if (!mapSounds) mapSounds = GetComponentInParent<MapSoundEffects>();
            if (mapSounds) mapSounds.PlayActorTalk(gameObject, cue, gain, this, spatial: true, radius: radius * .0254f, mixBeforeClamp: true);
        }

        private AudioSource CreateSpongifyAudioSource(float radius)
        {
            var source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 1f;
            source.maxDistance = radius * .0254f;
            return source;
        }

        private void ResetSpongifyFlight()
        {
            spongifyAirborne = SpongifyExtendedAim = measuringFall = false;
            if (SpongifyPads) SpongifyPads.ResetContacts();
        }

        internal void ResetAfterCutscene()
        {
            verticalSpeed = 0f;
            groundVelocity = Vector3.zero;
            knockedAirborne = false;
            ResetSpongifyFlight();
            ordinaryJump = false;
            lastPlatformContact = -2;
            platformVelocity = Vector3.zero;
            mount?.Cancel();
            suppressHeldInput = false;
        }

        internal bool TryRootKnockback(Vector3 velocity)
        {
            if (!isActiveAndEnabled || !controller.enabled || !controller.isGrounded || knockedAirborne ||
                verticalSpeed > 0 || (mount != null && mount.Active)) return false;
            verticalSpeed = velocity.y;
            groundVelocity = new Vector3(velocity.x, 0, velocity.z);
            knockedAirborne = true;
            return true;
        }

        private void OnDisable()
        {
            plantContacts.Clear();
            mount?.Cancel();
            suppressHeldInput = false;
            verticalSpeed = 0f;
            groundVelocity = Vector3.zero;
            ResetSpongifyFlight();
            ordinaryJump = false;
            lastPlatformContact = -2;
            platformVelocity = Vector3.zero;
            Cursor.lockState = CursorLockMode.None;
            if(!visual) visual=GetComponent<PlayableHarryVisual>();
            if(visual) visual.SetGameplay(false);
        }

        private void OnEnable()
        {
            if(!visual) visual=GetComponent<PlayableHarryVisual>();
            if(visual) visual.SetGameplay(true);
        }
    }
}
