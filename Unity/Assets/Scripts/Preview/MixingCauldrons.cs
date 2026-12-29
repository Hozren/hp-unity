using System;
using System.Collections;
using System.IO;
using Hp2.Geometry;
using Hp2.Dialogue;
using Hp2.Actors;
using Hp2.Cutscenes;
using Hp2.Models;
using Hp2.Music;
using Hp2.Packages;
using Hp2.Spells;
using UnityEngine;

namespace Hp2.Preview
{
    internal sealed class MixingCauldrons : MonoBehaviour
    {
        private ActorProperties settings;
        private CampaignState state;
        private CharacterController harry;
        private PreviewMovement movement;
        private PlayableHarryVisual visual;
        private Transform mapRoot;
        private Collider mapFloor;
        private MapSoundEffects sounds;
        private Func<string, bool> send;
        private AudioSource source;
        private string dataRoot;
        private DialogueTable menuText;
        private float nextHint;
        private Texture2D barkIcon, mucusIcon, potionIcon;
        private bool available, busy, inside;
        private bool holdsMovement, scriptRequested;
        private Vector3 standingPosition;
        private MapBeanPickups pickups;
        private MapParticleEffects effects;
        private Transform cauldronFx;
        private AudioSource bubbling;
        private bool mixedFx;
        // CauldronMixing.SetCauldronFX: attachedParticleOffset[0] = (0, 0, 25 UU),
        // attachedParticleClass[0] = Cauldron_Neutral / Cauldron_Mixed.
        private const float SmokeHeight = 25f * .0254f;
        private const float BubblingRadius = 16f * 32f * .0254f;
        private static readonly Quaternion SmokeRotation =
            Quaternion.Euler(-16323f * 360f / 65536f, 0f, 0f);

        internal static void Install(UnrealPackage package, Transform root, CampaignState state, Func<string, bool> send)
        {
            var defaults = new MapLightSettings(package);
            var floor = root.Find("Map geometry")?.GetComponent<Collider>();
            foreach (var actor in LevelActors.InLevel(package))
            {
                if (!package.ClassName(actor).Equals("CauldronMixing", StringComparison.OrdinalIgnoreCase)) continue;
                var settings = defaults.Read(actor);
                if (!settings.PresentIn(state.Current)) continue;
                var placed = root.Find(actor.Name);
                if (!placed) continue;
                var pot = placed.gameObject.AddComponent<MixingCauldrons>();
                pot.settings = settings;
                pot.dataRoot = Directory.GetParent(Path.GetDirectoryName(package.Path)).FullName;
                pot.available = settings.MixingEnabled;
                pot.state = state;
                pot.send = send;
                pot.harry = root.GetComponentInChildren<CharacterController>(true);
                pot.movement = root.GetComponentInChildren<PreviewMovement>(true);
                pot.visual = pot.harry ? pot.harry.GetComponentInChildren<PlayableHarryVisual>(true) : null;
                pot.mapRoot = root;
                pot.mapFloor = floor;
                pot.sounds = root.GetComponent<MapSoundEffects>();
                pot.pickups = root.GetComponent<MapBeanPickups>();
                pot.effects = root.GetComponent<MapParticleEffects>() ??
                    root.GetComponentInParent<MapParticleEffects>();
                pot.SetCauldronFx(false);
            }
        }

        // CauldronMixing starts in Idle with Cauldron_Neutral. During Mixing it
        // switches to Cauldron_Mixed and back to Neutral after the 4.5s hold.
        // The Neutral particle actor also owns the bubbling ambient sound.
        private void SetCauldronFx(bool mixed)
        {
            if (cauldronFx) Destroy(cauldronFx.gameObject);
            cauldronFx = null;
            mixedFx = mixed;
            if (effects)
            {
                string key = mixed ? "Cauldron_Mixed" : "Cauldron_Neutral";
                cauldronFx = effects.CreateEmitter(key, transform, Vector3.up * SmokeHeight, true);
                if (cauldronFx)
                {
                    cauldronFx.localPosition = Vector3.up * SmokeHeight;
                    cauldronFx.rotation = SmokeRotation;
                    var emitter = cauldronFx.GetComponent<OriginalParticleEmitter>();
                    if (emitter) emitter.SetContinuous();
                }
                else Debug.LogWarning($"Cauldron FX emitter missing: {key}");
            }
            if (bubbling) bubbling.Stop();
            if (!mixed) StartBubbling();
            Debug.Log($"Cauldron FX {name}: {(mixed ? "Cauldron_Mixed" : "Cauldron_Neutral")}");
        }

        private void StartBubbling()
        {
            if (mixedFx || !sounds || !isActiveAndEnabled) return;
            if (!bubbling) bubbling = MapSoundEffects.CreateActorSoundSource(gameObject, BubblingRadius);
            if (bubbling.isPlaying) return;
            bool played = sounds.PlayControlled(bubbling, "Exec_demo_level_SFX.cauldron_bubbling",
                224f / 255f, 90f / 64f, true, 1f, BubblingRadius);
            Debug.Log($"Cauldron bubbling {name} played={played}");
        }

        private void OnEnable()
        {
            if (effects && !cauldronFx) SetCauldronFx(mixedFx);
            else if (!mixedFx) StartBubbling();
        }

        private void OnDisable()
        {
            StopAllCoroutines();
            if (source) source.Stop();
            if (bubbling) bubbling.Stop();
            if (cauldronFx) Destroy(cauldronFx.gameObject);
            cauldronFx = null;
            ReleaseMovement();
            busy = inside = scriptRequested = false;
        }

        internal bool Configure(string actor, bool enable)
        {
            if (!actor.Equals(settings.CutName, StringComparison.OrdinalIgnoreCase) &&
                !actor.Equals(name, StringComparison.OrdinalIgnoreCase)) return false;
            available = enable;
            if (!enable) scriptRequested = false;
            return true;
        }

        internal bool Receive(string tag)
        {
            if (!tag.Equals(settings.Tag, StringComparison.OrdinalIgnoreCase) || settings.StartMixOn != 0) return false;
            scriptRequested = !Begin(false);
            return true;
        }

        private void Update()
        {
            if (Hp2.Player.CampaignPauseMenu.BlocksGameplayInput) return;
            if (scriptRequested && Begin(false)) scriptRequested = false;
            if (settings.StartMixOn != 1 || !harry || !harry.enabled || !movement || !movement.enabled) return;
            Vector3 delta = harry.transform.TransformPoint(harry.center) - transform.position;
            float radius = harry.radius + settings.CollisionRadius + harry.skinWidth;
            bool contact = Mathf.Abs(delta.y) <= harry.height * .5f + settings.CollisionHeight &&
                delta.x * delta.x + delta.z * delta.z <= radius * radius;
            inside = contact && (inside || Begin(true));
        }

        private bool Begin(bool bump)
        {
            if (busy) return true;
            if (!isActiveAndEnabled || Hp2.Player.CampaignPauseMenu.BlocksGameplayInput) return false;
            if (bump && state.Current.StartsWith("GState", StringComparison.OrdinalIgnoreCase) &&
                int.TryParse(state.Current.Substring(6), out int stage) && stage < 40)
            {
                if (Time.time < nextHint) return true;
                if (menuText == null) menuText = DialogueTable.Load(Path.Combine(dataRoot, "System", "HPMenu.rus"));
                string key = UnityEngine.Random.Range(0, 2) == 0 ? "Shared_Menu_0009" : "Shared_Menu_0010";
                if (menuText.TryGet(key, out var line))
                {
                    float duration = 3f + line.Text.Length * .01f;
                    var dialogue = DialoguePlayback.GetOrCreate(transform.parent.gameObject, dataRoot);
                    dialogue.ShowTimedCaption(line.Text, duration);
                    nextHint = Time.time + duration + .5f;
                }
                return true;
            }
            if (!available || state.WiggenBark == 0 || state.FlobberMucus == 0) return true;
            if (!movement || movement.MixingPotion || !harry || !harry.enabled ||
                !StandOnFloor(harry.transform.TransformPoint(harry.center))) return false;
            standingPosition = harry.transform.TransformPoint(harry.center);
            movement.ResetAfterCutscene();
            movement.MixingPotion = holdsMovement = true;
            busy = true;
            try
            {
                if (bump) send(settings.Event);
                if (isActiveAndEnabled) StartCoroutine(Mix());
            }
            catch
            {
                ReleaseMovement();
                busy = false;
                throw;
            }
            return true;
        }

        private bool StandOnFloor(Vector3 nearCenter)
        {
            // The trigger cylinder reaches below the floor. Resolve a standing pose
            // before holding movement, or the controller can resume inside the mesh.
            var center = harry.transform.TransformPoint(harry.center);
            float halfHeight = harry.height * .5f;
            float segment = Mathf.Max(0f, halfHeight - harry.radius);
            float radius = Mathf.Max(.01f, harry.radius - .01f);
            float bestDistance = float.PositiveInfinity;
            Vector3 standingCenter = nearCenter;
            Physics.SyncTransforms();
            var start = nearCenter + Vector3.up * (halfHeight + .05f);
            float minNormalY = Mathf.Max(.01f, Mathf.Cos(harry.slopeLimit * Mathf.Deg2Rad));
            foreach (var hit in Physics.RaycastAll(start, Vector3.down, harry.height + .25f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                if (hit.normal.y < minNormalY || !BlocksPlayer(hit.collider) ||
                    (hit.collider != mapFloor && !hit.collider.TryGetComponent<MoverBrush>(out _))) continue;
                var candidate = hit.point + Vector3.up * (halfHeight + .01f);
                if (candidate.y - nearCenter.y > halfHeight + harry.radius + harry.skinWidth) continue;
                float distance = Mathf.Abs(candidate.y - nearCenter.y);
                if (distance >= bestDistance) continue;
                var contacts = Physics.OverlapCapsule(candidate - Vector3.up * segment, candidate + Vector3.up * segment,
                    radius, Physics.AllLayers, QueryTriggerInteraction.Ignore);
                if (Array.Exists(contacts, BlocksPlayer)) continue;
                standingCenter = candidate;
                bestDistance = distance;
            }
            if (float.IsPositiveInfinity(bestDistance)) return false;
            var previousPosition = harry.transform.position;
            if (harry.isGrounded && (standingCenter - center).sqrMagnitude <= .025f * .025f) return true;
            MoveCylinder(previousPosition + standingCenter - center);
            var contact = harry.Move(Vector3.down * Mathf.Max(.04f, harry.skinWidth + .02f));
            if ((contact & CollisionFlags.Below) != 0) return true;
            MoveCylinder(previousPosition);
            return false;
        }

        private bool BlocksPlayer(Collider collider) => collider && collider != harry &&
            collider.transform.IsChildOf(mapRoot) &&
            !Physics.GetIgnoreLayerCollision(collider.gameObject.layer, harry.gameObject.layer) &&
            !Physics.GetIgnoreCollision(collider, harry);

        private void MoveCylinder(Vector3 position)
        {
            harry.enabled = false;
            harry.transform.position = position;
            harry.enabled = true;
            Physics.SyncTransforms();
        }

        private void ReleaseMovement(bool restOnFloor = false)
        {
            if (!holdsMovement) return;
            holdsMovement = false;
            if (!movement) return;
            if (restOnFloor && movement.isActiveAndEnabled && harry && harry.enabled)
            {
                Vector3 center = harry.transform.TransformPoint(harry.center);
                Vector3 offset = center - standingPosition;
                if (!StandOnFloor(center) && offset.x * offset.x + offset.z * offset.z <= .1f * .1f)
                    StandOnFloor(standingPosition);
            }
            if (visual && visual.Model && visual.Model.IsPlayingSequence("MixPotion"))
                visual.ResumeAfterMount();
            movement.ResetAfterCutscene();
            movement.MixingPotion = false;
        }

        private IEnumerator Mix()
        {
            try
            {
                if (!potionIcon)
                {
                    var menu = UnrealPackage.Open(Path.Combine(dataRoot, "Textures", "HP2_Menu.utx"));
                    var textures = new SurfaceTextures(menu);
                    barkIcon = BeanRoomTimer.ReadIcon(menu, textures, "HP2WiggentreeBark");
                    mucusIcon = BeanRoomTimer.ReadIcon(menu, textures, "HP2FlobberwormMucus");
                    potionIcon = BeanRoomTimer.ReadIcon(menu, textures, "HP2WiggenwellPotion");
                }
                int count = Math.Min(state.WiggenBark, state.FlobberMucus);
                yield return new WaitForSeconds(.5f + .2f * count);
                var model = visual ? visual.Model : null;
                if (harry)
                {
                    var direction = Vector3.ProjectOnPlane(transform.position - harry.transform.position, Vector3.up);
                    if (direction.sqrMagnitude > .0001f) harry.transform.rotation = Quaternion.LookRotation(direction);
                }
                if (model) model.PlaySequence("MixPotion", true);
                if (!source) source = gameObject.AddComponent<AudioSource>();
                int sound = UnityEngine.Random.Range(1, 5);
                sounds?.PlayAt(source, "Magic_sfx.cauldron_stir_loop" + (sound == 1 ? "" : sound.ToString()));
                yield return new WaitForSeconds(1f);
                for (int i = 0; i < count; i++)
                {
                    yield return new WaitForSeconds(.25f);
                    if (!state.MixWiggenwellPotion()) break;
                    if (pickups)
                        pickups.AnimateRewardItem("WWellCauldronBottle", transform.position + Vector3.up * (40f * .0254f),
                            PickupBanner.Kind.Potion, flightTime: .5f);
                    yield return new WaitForSeconds(.25f);
                }
                SetCauldronFx(true);
                yield return new WaitForSeconds(.3f);
                source.Stop();
                sounds?.PlayAt(source, "Magic_sfx.Potion_complete");
                ReleaseMovement(restOnFloor: true);
                Debug.Log("Wiggenwell mixed at " + name + ": " + state.WiggenwellPotions);
                yield return new WaitForSeconds(4.5f);
                SetCauldronFx(false);
            }
            finally
            {
                if (holdsMovement && source) source.Stop();
                ReleaseMovement();
                busy = false;
            }
        }

        private void OnGUI()
        {
            if (!busy) return;
            float scale = Mathf.Min(Screen.width / 640f, Screen.height / 480f);
            float x = 4f * scale;
            float bottom = Screen.height * .875f;
            if (state.FlobberMucus > 0) x += DrawItem(mucusIcon, state.FlobberMucus, x, bottom, scale);
            if (state.WiggenBark > 0) DrawItem(barkIcon, state.WiggenBark, x, bottom, scale);
            if (potionIcon && state.WiggenwellPotions > 0)
                DrawItem(potionIcon, state.WiggenwellPotions, Screen.width - (4 + potionIcon.width) * scale, bottom, scale);
        }

        private static float DrawItem(Texture2D icon, int count, float x, float bottom, float scale)
        {
            if (!icon) return 0;
            var rect = new Rect(x, bottom - icon.height * scale, icon.width * scale, icon.height * scale);
            GUI.DrawTexture(rect, icon);
            GUI.Label(new Rect(x + rect.width * .6f, bottom - 22 * scale, 40 * scale, 24 * scale), count.ToString());
            return rect.width;
        }

        private void OnDestroy()
        {
            if (barkIcon) Destroy(barkIcon);
            if (mucusIcon) Destroy(mucusIcon);
            if (potionIcon) Destroy(potionIcon);
        }

    }
}
