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
using UnityEngine;

namespace Hp2.Preview
{
    internal sealed class MixingCauldrons : MonoBehaviour
    {
        private ActorProperties settings;
        private CampaignState state;
        private CharacterController harry;
        private PreviewMovement movement;
        private MapSoundEffects sounds;
        private Func<string, bool> send;
        private AudioSource source;
        private string dataRoot;
        private DialogueTable menuText;
        private float nextHint;
        private Texture2D barkIcon, mucusIcon, potionIcon;
        private bool available, busy, inside;

        internal static void Install(UnrealPackage package, Transform root, CampaignState state, Func<string, bool> send)
        {
            var defaults = new MapLightSettings(package);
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
                pot.sounds = root.GetComponent<MapSoundEffects>();
            }
        }

        internal bool Configure(string actor, bool enable)
        {
            if (!actor.Equals(settings.CutName, StringComparison.OrdinalIgnoreCase) &&
                !actor.Equals(name, StringComparison.OrdinalIgnoreCase)) return false;
            available = enable;
            return true;
        }

        internal bool Receive(string tag)
        {
            if (!tag.Equals(settings.Tag, StringComparison.OrdinalIgnoreCase) || settings.StartMixOn != 0) return false;
            Begin(false);
            return true;
        }

        private void Update()
        {
            if (settings.StartMixOn != 1 || !harry || !harry.enabled || !movement || !movement.enabled) return;
            Vector3 delta = harry.transform.TransformPoint(harry.center) - transform.position;
            float radius = harry.radius + settings.CollisionRadius + harry.skinWidth;
            bool contact = Mathf.Abs(delta.y) <= harry.height * .5f + settings.CollisionHeight &&
                delta.x * delta.x + delta.z * delta.z <= radius * radius;
            if (contact && !inside) Begin(true);
            inside = contact;
        }

        private void Begin(bool bump)
        {
            if (busy) return;
            if (bump && state.Current.StartsWith("GState", StringComparison.OrdinalIgnoreCase) &&
                int.TryParse(state.Current.Substring(6), out int stage) && stage < 40)
            {
                if (Time.time < nextHint) return;
                if (menuText == null) menuText = DialogueTable.Load(Path.Combine(dataRoot, "System", "HPMenu.rus"));
                string key = UnityEngine.Random.Range(0, 2) == 0 ? "Shared_Menu_0009" : "Shared_Menu_0010";
                if (menuText.TryGet(key, out var line))
                {
                    float duration = 3f + line.Text.Length * .01f;
                    var dialogue = DialoguePlayback.GetOrCreate(transform.parent.gameObject, dataRoot);
                    dialogue.ShowTimedCaption(line.Text, duration);
                    nextHint = Time.time + duration + .5f;
                }
                return;
            }
            if (!available || state.WiggenBark == 0 || state.FlobberMucus == 0) return;
            busy = true;
            if (bump) send(settings.Event);
            StartCoroutine(Mix());
        }

        private IEnumerator Mix()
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
            if (movement) movement.MixingPotion = true;
            yield return new WaitForSeconds(.5f + .2f * count);
            var visual = harry ? harry.GetComponentInChildren<PlayableHarryVisual>(true) : null;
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
                state.MixWiggenwellPotion();
                yield return new WaitForSeconds(.25f);
            }
            yield return new WaitForSeconds(.3f);
            source.Stop();
            sounds?.PlayAt(source, "Magic_sfx.Potion_complete");
            if (visual) visual.ResumeAfterMount();
            if (movement) movement.MixingPotion = false;
            Debug.Log("Wiggenwell mixed at " + name + ": " + state.WiggenwellPotions);
            yield return new WaitForSeconds(4.5f);
            busy = false;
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

        private void OnDisable()
        {
            if (busy && movement) movement.MixingPotion = false;
        }
    }
}
