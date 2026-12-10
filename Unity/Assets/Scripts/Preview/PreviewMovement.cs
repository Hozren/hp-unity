using System;
using System.Collections.Generic;
using System.IO;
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
        private Vector3 groundVelocity;
        internal float AragogRunMultiplier { get; set; } = 1f;
        private float speed, airSpeed, jumpVelocity, groundJumpSpeed, acceleration, airControl, terminalVelocity, maxStepHeight;
        private bool ordinaryJump, checkingMountContact;
        private RaycastHit mountWall;
        private readonly HashSet<SpikyPlantBehavior> plantContacts = new HashSet<SpikyPlantBehavior>();
        internal bool MixingPotion { get; set; }
        internal bool PickingIngredient { get; set; }
        internal VendorInteractions Vendors { get; set; }
        internal bool NpcAlarm { get; set; }
        // bMoveWhileCasting=False in the original stops horizontal input while a
        // spell is charged/aimed. SpellInteraction owns this flag each frame.
        internal bool Casting { get; set; }
        private int ectoplasmContacts;
        private float ectoplasmSpeed;
        internal void EctoplasmContact(bool touching)
        {
            ectoplasmContacts = Mathf.Max(0, ectoplasmContacts + (touching ? 1 : -1));
            if (!visual) visual = GetComponent<PlayableHarryVisual>();
            if (visual) visual.SetEctoplasm(ectoplasmContacts > 0);
        }
        public bool ReplayInput { get; set; }
        internal Hp2.Spells.SpongifyPads SpongifyPads;
        private bool spongifyAirborne;
        private float spongifyGravity;

        private static float Read(UnrealPackage package, PackageExport type, string name)
        {
            if (type == null || !TaggedDefaults.TryFloat(package, type, name, out var value))
                throw new InvalidDataException("Missing player setting " + name);
            return value;
        }

        public void Initialize(CharacterController character, Transform cameraTransform, UnrealPackage map, Collider worldCollider)
        {
            controller = character;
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

        public void ApplyInput(Vector2 axes, bool jump, float mouseX, float mouseY, float dt)
        {
            if (!isActiveAndEnabled || MixingPotion || PickingIngredient || NpcAlarm) return;
            if (mount != null && mount.Active) { mount.Advance(dt); return; }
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
            rider.Move(displacement);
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
            // Original Harry.MoveWhileCasting(): primary fire (bAltFire == 0) always
            // allows movement; the bMoveWhileCasting ini option only gates alternate
            // fire. Holding LMB to aim must not stop Harry from running.
            Vector3 horizontal=transform.right*input.x+transform.forward*input.y;
            bool platformContact = Time.frameCount - lastPlatformContact <= 1;
            bool grounded = (controller.isGrounded || platformContact) && verticalSpeed <= 0f;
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
            controller.stepOffset = walking ? maxStepHeight : 0f;
            float gravity = spongifyAirborne ? spongifyGravity : -13.0048f;
            float startVerticalSpeed = verticalSpeed;
            verticalSpeed = Mathf.Max(verticalSpeed + gravity * delta, -terminalVelocity);
            float moveSpeed = ectoplasmContacts > 0 ? ectoplasmSpeed :
                (ordinaryJump ? groundJumpSpeed : (walking ? speed : airSpeed) * AragogRunMultiplier);
            if ((!knockedAirborne && !spongifyAirborne && walking) || horizontal.sqrMagnitude > 0f)
                groundVelocity = Vector3.MoveTowards(groundVelocity, Vector3.ClampMagnitude(horizontal, 1f) * moveSpeed,
                    acceleration * (!knockedAirborne && walking ? 1f : airControl) * delta);
            mountWall = default;
            checkingMountContact = mount != null && groundVelocity.sqrMagnitude > .0001f;
            var collision = controller.Move((groundVelocity + Vector3.up * (.5f * (startVerticalSpeed + verticalSpeed))) * delta);
            checkingMountContact = false;
            controller.stepOffset = maxStepHeight;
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
                if (spongifyAirborne)
                    groundVelocity = Vector3.ClampMagnitude(groundVelocity, speed);
                spongifyAirborne = false;
                if (SpongifyPads && SpongifyPads.TryBounce(controller, out var launch, out spongifyGravity))
                {
                    spongifyAirborne = true;
                    verticalSpeed = launch.y;
                    groundVelocity = new Vector3(launch.x, 0, launch.z);
                    if (!visual) visual = GetComponent<PlayableHarryVisual>();
                    if (visual) visual.Spongify();
                    if (follow) follow.SpongifyPitch();
                    return;
                }
            }
            if (knockedAirborne && verticalSpeed <= 0 && (collision & CollisionFlags.Below) != 0) knockedAirborne = false;
            if(!visual) visual=GetComponent<PlayableHarryVisual>();
            if (mountWall.collider && mount.TryBegin(mountWall, visual, !walking))
            {
                if (follow) follow.FaceMount(transform.eulerAngles.y);
                groundVelocity = Vector3.zero;
                verticalSpeed = 0;
                ordinaryJump = spongifyAirborne = knockedAirborne = false;
                return;
            }
            if (visual && !spongifyAirborne)
                visual.Move(input, controller.isGrounded, jumped, runningJump, jumpPressed && !jumped, delta);
        }

        internal void ResetAfterCutscene()
        {
            verticalSpeed = 0f;
            groundVelocity = Vector3.zero;
            knockedAirborne = false;
            spongifyAirborne = false;
            ordinaryJump = false;
            lastPlatformContact = -2;
            platformVelocity = Vector3.zero;
            mount?.Cancel();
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
            verticalSpeed = 0f;
            groundVelocity = Vector3.zero;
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


