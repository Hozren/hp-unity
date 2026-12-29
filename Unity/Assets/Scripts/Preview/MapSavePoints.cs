using System;
using System.Collections.Generic;
using Hp2.Actors;
using Hp2.Geometry;
using Hp2.Packages;
using Hp2.Player;
using UnityEngine;

namespace Hp2.Preview
{
    internal sealed class MapSavePoints : MonoBehaviour, IMapCheckpoint
    {
        private sealed class Book
        {
            public string Name;
            public Transform Model;
            public Hp2.Models.CharacterModel Skin;
            public Vector3 Origin;
            public Vector3 Offset;
            public ActorProperties Volume;
            public bool Used, Inside;
            public float Ready, Cooldown;
        }
        [Serializable] private sealed class Saved
        {
            public List<BookState> books = new List<BookState>();
            public int health;
            public double bookClock;
            public bool drinking, gulpPlayed;
            public Hp2.Models.CutsceneBoneAnimation.SavedChannel potionAnimation;
        }
        [Serializable] private sealed class BookState
        {
            public string name;
            public bool used, inside;
            public float wait;
        }
        private readonly List<Book> books = new List<Book>();
        private BspWorld bsp;
        private ActorProperties[] zones;
        private string[] zoneNames;
        private MapPreview owner;
        internal static MapSavePoints Current { get; private set; }
        internal Transform Player => player ? player.transform : null;
        internal Hp2.Cutscenes.CampaignState State => owner.State;
        private CharacterController player;
        private PreviewMovement movement;
        private Hp2.Models.PlayableHarryVisual visual;
        private CampaignSaveNotice saveNotice;
        private Hp2.Cutscenes.CampaignState potionState;
        private float potionStarted;
        private bool potionGulpPlayed;
        private AudioSource potionAudio;
        private int minAfterDeath;
        private float damageMultiplier, minimumDamage;
        private bool autoQuaff;
        private double bookClockOrigin;
        private const double BookPeriod = 2.0 * Math.PI / 3.0;
        private float nextPain;
        private int lastZone = -1;

        internal static void Install(UnrealPackage map, MapPreview owner, MapSceneContents scene, BspWorld bsp, string group)
        {
            var node = scene.gameObject.AddComponent<MapSavePoints>();
            node.bookClockOrigin = Time.timeAsDouble;
            Current = node;
            PickupBanner.Install(scene.gameObject, System.IO.Directory.GetParent(System.IO.Path.GetDirectoryName(map.Path)).FullName);
            node.owner = owner;
            node.bsp = bsp;
            node.damageMultiplier = 1f;
            node.minimumDamage = 1f;
            node.autoQuaff = true;
            node.zones = new ActorProperties[bsp.ZoneActors.Length];
            node.zoneNames = new string[bsp.ZoneActors.Length];
            var settings = new MapLightSettings(map);
            for (int i=0; i<bsp.ZoneActors.Length; i++)
            {
                int reference=bsp.ZoneActors[i];
                if (reference<=0 || reference>map.Exports.Length) continue;
                var actor=map.Exports[reference-1];
                node.zones[i]=settings.Read(actor);
                node.zoneNames[i]=actor.Name;
            }
            node.player=scene.Player;
            node.movement=node.player.GetComponent<PreviewMovement>();
            node.visual=node.player.GetComponent<Hp2.Models.PlayableHarryVisual>();
            string gameRoot = System.IO.Path.GetDirectoryName(System.IO.Path.GetDirectoryName(map.Path));
            node.saveNotice = CampaignSaveNotice.Ensure(node.gameObject, gameRoot);
            node.gameObject.AddComponent<PlayerHealthDisplay>().Initialize(node, gameRoot);
            PlayerSettings.Load(gameRoot);
            string system = System.IO.Path.Combine(gameRoot, "System", "hgame.u");
            var game=UnrealPackage.Open(system);
            var harry=Array.Find(game.Exports, e=>e.ClassIndex==0 && e.Name.Equals("harry",StringComparison.OrdinalIgnoreCase));
            TaggedDefaults.TryInt(game,harry,"iMinHealthAfterDeath",out node.minAfterDeath);
            string config = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(system), "DefUser.ini");
            string documents = System.IO.Path.Combine(Hp2.Player.PlayerSettings.ConfigDirectory(), "User.ini");
            string userConfig = System.IO.File.Exists(documents) ? documents : config;
            string multiplier = "fDamageMultiplier_" + new[]{"Easy","Medium","Hard"}[PlayerSettings.Difficulty];
            TaggedDefaults.TryFloat(game, harry, multiplier, out node.damageMultiplier);
            TaggedDefaults.TryFloat(game, harry, "fMinDamageScalar", out node.minimumDamage);
            TaggedDefaults.TryBool(game, harry, "bAutoQuaff", out node.autoQuaff);
            bool harrySection = false;
            if (System.IO.File.Exists(userConfig))
                foreach (var raw in System.IO.File.ReadLines(userConfig))
                {
                    string line = raw.Trim();
                    if (line.StartsWith("[")) { harrySection = line.Equals("[HGame.Harry]", StringComparison.OrdinalIgnoreCase); continue; }
                    if (!harrySection) continue;
                    var pair = line.Split(new[]{'='},2);
                    if (pair.Length != 2) continue;
                    if (pair[0].Equals("bAutoQuaff", StringComparison.OrdinalIgnoreCase) && bool.TryParse(pair[1],out var auto))
                        node.autoQuaff = auto;
                    if (pair[0].Equals(multiplier,StringComparison.OrdinalIgnoreCase) &&
                        float.TryParse(pair[1],System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out float scale))
                        node.damageMultiplier = scale;
                }
            foreach (var e in LevelActors.InLevel(map))
            {
                if (map.ClassName(e)!="SavePoint") continue;
                var data=settings.Read(e);
                if (!data.PresentIn(group)) continue;
                var model = scene.transform.Find(e.Name);
                node.books.Add(new Book { Name=e.Name, Model=model,
                    Skin=model ? model.GetComponentInChildren<Hp2.Models.CharacterModel>(true) : null,
                    Origin=data.Position, Volume=data, Cooldown=settings.Resolve(map,e.ClassIndex).BookWait });
            }
        }

        private ActorProperties Zone(Vector3 at, out int index)
        {
            index=bsp.FindZone(at.z/.0254f,at.x/.0254f,at.y/.0254f);
            return (uint)index<zones.Length ? zones[index] : null;
        }
        private static bool Pain(ActorProperties zone) => zone!=null && (zone.PainZone || zone.ZoneDamage!=0);

        private void LateUpdate()
        {
            if (CampaignPauseMenu.DebugOpen) return;
            if (potionState != null)
            {
                if (!potionGulpPlayed && Time.time - potionStarted >= .5f)
                {
                    potionGulpPlayed = true;
                    PlayPotionSound("Har_Emotes.gulping" + UnityEngine.Random.Range(2, 5));
                }
                if (!visual || !visual.DrinkingPotion) FinishPotion();
            }
            UpdateBookMotion();
            if (!player || !player.enabled || !movement.enabled) return;
            var center=player.transform.TransformPoint(player.center);
            float half=player.height*.5f;
            var foot=Zone(center-Vector3.up*half,out int index);
            var middle=Zone(center,out int middleIndex);
            if (index!=lastZone) { nextPain=Time.time+.01f; lastZone=index; }
            if (!owner.State.DebugInvulnerable && middle!=null && middle.KillZone) { Die(middleIndex); return; }
            if (!owner.State.DebugInvulnerable && Pain(foot) && Time.time>=nextPain)
            {
                int amount=foot.ZoneDamage;
                string type=foot.ZoneDamageType;
                if (amount>0 && (string.IsNullOrEmpty(type)||type.Equals("None",StringComparison.OrdinalIgnoreCase)||
                    type.Equals("ZonePain",StringComparison.OrdinalIgnoreCase)||type.Equals("pit",StringComparison.OrdinalIgnoreCase))) { Die(index); return; }
                float depth=.4f+(Pain(middle)?.4f:0f)+(Pain(Zone(center+Vector3.up*half,out _))?.2f:0f);
                owner.State.Health=Mathf.Min(100,owner.State.Health-(int)(amount*depth));
                if (owner.State.Health<=0) { Die(index); return; }
                nextPain=Time.time+1f;
            }
            foreach (var book in books)
            {
                if (book.Used || Time.time<book.Ready) continue;
                bool touching=TriggerVolume.Overlaps(book.Volume,center-book.Offset,player.radius,half);
                bool enter=touching&&!book.Inside;
                book.Inside=touching;
                if (!enter) continue;
                book.Used=book.Volume.SaveOnce;
                book.Ready=Time.time+book.Cooldown;
                if (book.Used && book.Model) book.Model.gameObject.SetActive(false);
                else if (book.Skin && book.Cooldown > 0) book.Skin.SetOpacity(0f);
                saveNotice?.Show();
                owner.SaveAtBook(minAfterDeath);
                Debug.Log("SavePoint "+book.Name+" saved at "+player.transform.position.ToString("F3"));
            }
        }

        private void UpdateBookMotion()
        {
            float phase = (float)((Time.timeAsDouble - bookClockOrigin) % BookPeriod);
            foreach (var book in books)
            {
                if (book.Used) continue;
                float remaining = book.Ready - Time.time;
                if (remaining <= 0f)
                {
                    book.Offset = BookOffset(book.Volume.Rotation, book.Volume.BookBob * .0254f, phase);
                    if (book.Model) book.Model.position = book.Origin + book.Offset;
                }
                if (book.Model && !book.Model.gameObject.activeSelf) book.Model.gameObject.SetActive(true);
                if (book.Skin)
                    book.Skin.SetOpacity(BookOpacity(remaining, book.Cooldown));
            }
        }

        internal static Vector3 BookOffset(Quaternion rotation, float amplitude, float phase) =>
            rotation * new Vector3(0f, amplitude * Mathf.Sin(phase * 6f), amplitude * .2f * Mathf.Cos(phase * 3f));

        internal static float BookOpacity(float remaining, float cooldown) =>
            cooldown > 0f ? 1f - Mathf.Clamp01(remaining / cooldown) : 1f;
        private void Die(int zone)
        {
            Debug.Log("Harry died in "+zoneNames[zone]+"; restoring campaign checkpoint");
            CampaignSaves.Respawn(owner, minAfterDeath);
        }
        internal bool TryDrinkPotion(bool rescue = false)
        {
            var state = owner.State;
            if (potionState != null || state.Health >= 100 || state.WiggenwellPotions < 1) return false;
            if (rescue) state.Health = Mathf.Max(1, state.Health);
            // Reserve the dose before cancelling the aim. A committed cast can change the scene.
            potionState = state;
            potionStarted = Time.time;
            potionGulpPlayed = false;
            var spells = GetComponent<Hp2.Spells.SpellInteraction>();
            spells?.StopOrdinaryAimForDrink();
            if (isActiveAndEnabled && (!visual || !visual.DrinkPotion(FinishPotion))) FinishPotion();
            return true;
        }

        private void RestorePotion(Saved saved)
        {
            if (!saved.drinking || owner.State.WiggenwellPotions < 1) return;
            potionState = owner.State;
            potionStarted = Time.time - (saved.potionAnimation?.time ?? 0f);
            potionGulpPlayed = saved.gulpPlayed;
            if (!visual || !visual.DrinkPotion(FinishPotion, saved.potionAnimation)) FinishPotion();
        }

        private void FinishPotion()
        {
            var state = potionState;
            potionState = null;
            if (visual) visual.EndPotionAnimation();
            // A death or a debug reload installs a different state before disabling this scene.
            if (state == null || state != owner.State || !state.FinishWiggenwellDrink()) return;
            if (isActiveAndEnabled) PlayPotionSound("Magic_sfx.health_boost1");
            Debug.Log($"Drank Wiggenwell potion: health={state.Health}, remaining={state.WiggenwellPotions}");
        }

        private void OnDisable()
        {
            if (potionState != null) FinishPotion();
        }

        private void PlayPotionSound(string key)
        {
            var sounds = GetComponent<Hp2.Music.MapSoundEffects>();
            if (!sounds || !player) return;
            if (!potionAudio) potionAudio = Hp2.Music.MapSoundEffects.CreateActorSoundSource(player.gameObject);
            sounds.PlayAt(potionAudio, key);
        }

        internal int Hurt(int rawDamage, Action beforeHealthChange = null, bool ordinaryKnockBack = true) =>
            ApplyDamage(rawDamage, beforeHealthChange, projectile: false, suppressHealthDamage: false,
                ordinaryKnockBack: ordinaryKnockBack);

        internal int HurtByProjectile(int rawDamage, bool suppressHealthDamage = false) =>
            ApplyDamage(rawDamage, null, projectile: true, suppressHealthDamage);

        private int ApplyDamage(int rawDamage, Action beforeHealthChange, bool projectile, bool suppressHealthDamage,
            bool ordinaryKnockBack = true)
        {
            if (CampaignPauseMenu.DebugOpen || owner.State.DebugInvulnerable || owner.State.Health <= 0) return 0;
            if (damageMultiplier <= 0f) damageMultiplier = 1f;
            int damage = suppressHealthDamage ? 0 : (int)Mathf.Max(rawDamage * damageMultiplier, minimumDamage);
            // Harry.TakeDamage drops the forearm bottle and exits the drink state before damage.
            if (potionState != null && visual && visual.DrinkingPotion) FinishPotion();
            var spells = GetComponent<Hp2.Spells.SpellInteraction>();
            if (projectile) spells?.ReactToProjectileImpact(damage);
            else if (damage > 0)
            {
                spells?.ReleaseHorklumpCarry("damage");
                spells?.InterruptSwordCharge();
                // An accepted cast exits before ordinary damage changes health, including a lethal hit.
                if (ordinaryKnockBack && beforeHealthChange == null &&
                    (damage < owner.State.Health || spells?.WandCastInProgress == true))
                {
                    spells?.ReactToOrdinaryWandDamage();
                    if (!isActiveAndEnabled) return 0;
                }
            }
            beforeHealthChange?.Invoke();
            // A committed close-range cast can run a receiver synchronously.
            if ((projectile || beforeHealthChange != null) && !isActiveAndEnabled) return 0;
            if (suppressHealthDamage) return 0;
            owner.State.Health = Mathf.Max(0, owner.State.Health - damage);
            Debug.Log($"Harry damaged {damage} (raw {rawDamage}), health {owner.State.Health}");
            if (owner.State.Health == 0)
            {
                if (autoQuaff && potionState == owner.State) owner.State.Health = 1;
                else if (!autoQuaff || !TryDrinkPotion(rescue: true)) CampaignSaves.Respawn(owner, minAfterDeath);
            }
            return damage;
        }

        internal void DebugDie()
        {
            Debug.Log("Harry died by debug command; restoring campaign checkpoint");
            CampaignSaves.Respawn(owner, minAfterDeath);
        }
        public string CaptureCheckpoint()
        {
            var saved = new Saved { bookClock = (Time.timeAsDouble - bookClockOrigin) % BookPeriod,
                drinking = potionState != null, gulpPlayed = potionGulpPlayed,
                potionAnimation = potionState != null && visual ? visual.CapturePotionAnimation() : null };
            foreach (var b in books) saved.books.Add(new BookState{name=b.Name,inside=b.Inside,used=b.Used,wait=Mathf.Max(0,b.Ready-Time.time)});
            return JsonUtility.ToJson(saved);
        }
        public void RestoreCheckpoint(string data)
        {
            var saved=JsonUtility.FromJson<Saved>(data);
            // Older checkpoints stored the book's health floor inside the world snapshot.
            if (saved.health > 0) owner.State.Health=saved.health;
            bookClockOrigin=Time.timeAsDouble-saved.bookClock;
            RestorePotion(saved);
            foreach (var row in saved.books)
            {
                var b=books.Find(item=>item.Name==row.name);
                if (b==null) continue;
                b.Inside=row.inside; b.Used=row.used; b.Ready=Time.time+row.wait;
                if (b.Model) b.Model.gameObject.SetActive(!b.Used);
                if (!b.Used && b.Skin) b.Skin.SetOpacity(BookOpacity(row.wait,b.Cooldown));
            }
        }
    }
}
