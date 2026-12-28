using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Hp2.Actors;
using Hp2.Cutscenes;
using Hp2.Dialogue;
using Hp2.Geometry;
using Hp2.Models;
using Hp2.Music;
using Hp2.Packages;
using Hp2.Player;
using Hp2.Spells;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Hp2.Preview
{
    internal sealed class VendorInteractions : MonoBehaviour
    {
        private const float Unit = .0254f;
        private enum Product { Nimbus, Armor, Bark, Mucus, Bronze, Silver, Duel, None }

        private sealed class Seller
        {
            internal CharacterModel Model;
            internal ActorProperties Data;
            internal Product Product;
            internal VendorDuels.Offer Duel;
            internal int Rank, Voice;
            internal int ContactFrame = -100;
            internal string CutName;
            internal bool LureRange, Contact;
            internal Transform Actor => Model.transform.parent;
        }

        private readonly List<Seller> sellers = new List<Seller>();
        private readonly Dictionary<Collider, Seller> blockers = new Dictionary<Collider, Seller>();
        private readonly Dictionary<CampaignState.VendorDrop, Rigidbody> pending = new Dictionary<CampaignState.VendorDrop, Rigidbody>();
        private readonly Dictionary<int, (Product product, string type)> cards = new Dictionary<int, (Product, string)>();
        private readonly List<(int id, string after)> cardSources = new List<(int, string)>();
        private string assignedState;
        private CampaignState state;
        private CharacterController player;
        private PreviewMovement movement;
        private DialoguePlayback dialogue;
        private PickupBanner pickupBanner;
        private DialogueTable menuText;
        private CutsceneDirector director;
        private CutsceneCamera shot;
        private MapSoundEffects sounds;
        private AudioSource effects, speech, popupSpeech;
        private Seller active, popup;
        private Transform twinActor;
        private Quaternion restoredVendor, restoredTwin;
        private CursorLockMode previousCursor;
        private bool previousCursorVisible, ready, ownsShot;
        private float popupEnd, nextLure;
        private int price, reply;
        private string offeredLine, menuSubtitle;
        private Func<MapTransition, bool> travel;
        private string mapName;
        private VendorDuels duels;
        private Texture2D left, right, button, highlight;
        private readonly Texture2D[] productIcons = new Texture2D[7];
        private GUIStyle hudText;

        internal static void Install(UnrealPackage map, Transform root, CampaignState state, CutsceneDirector director,
            Func<MapTransition, bool> travel)
        {
            var node = root.gameObject.AddComponent<VendorInteractions>();
            node.state = state;
            node.mapName = Path.GetFileNameWithoutExtension(map.Path);
            node.director = director;
            node.shot = root.GetComponent<CutsceneCamera>();
            node.travel = travel;
            node.player = root.GetComponentInChildren<CharacterController>(true);
            node.movement = node.player.GetComponent<PreviewMovement>();
            node.movement.Vendors = node;
            node.sounds = root.GetComponent<MapSoundEffects>();
            var settings = new MapLightSettings(map);
            string data = Directory.GetParent(Path.GetDirectoryName(map.Path)).FullName;
            string system = Path.Combine(data, "System");
            var game = UnrealPackage.Open(Path.Combine(system, "hgame.u"));
            node.LoadCardSources(game, map, settings);

            foreach (var entry in LevelActors.InLevel(map))
            {
                var spec = settings.Resolve(map, entry.ClassIndex);
                if (!spec.CharacterSells.HasValue) continue;
                spec = settings.Read(entry);
                int rank = spec.VendorDuelRank ?? 0;
                Product product = rank > 0 ? Product.Duel : (Product)(spec.CharacterSells ?? (byte)Product.None);
                if (product >= Product.None) continue;
                var model = root.Find(entry.Name)?.GetComponentInChildren<CharacterModel>(true);
                VendorDuels.Offer duel = null;
                if (product == Product.Duel)
                {
                    node.duels ??= new VendorDuels(game, system);
                    duel = node.duels.At(rank);
                    if (duel == null) continue;
                    if (model) model.transform.parent.gameObject.SetActive(false);
                    model = node.duels.CreateAppearance(root, entry.Name, spec, duel);
                }
                if (!model) continue;
                int voice = spec.VendorDialogSet ?? 7;
                if (voice == 5 && (product == Product.Bronze || product == Product.Silver)) voice = 4;
                var seller = new Seller { Model = model, Data = spec, Product = product, Rank = rank, Voice = voice,
                    Duel = duel, CutName = string.IsNullOrEmpty(spec.CutName) ? entry.Name : spec.CutName };
                node.sellers.Add(seller);
                if (product == Product.Duel || spec.CollideActors && spec.BlocksPlayers)
                {
                    var body = PawnBumpLines.InstallBlocker(seller.Actor, spec.CollisionRadius, spec.CollisionHeight);
                    if (body) node.blockers[body] = seller;
                }
                if (product != Product.Duel && spec.CollideActors) model.PlaySequence("vendor_idle", true);
            }
            node.AssignStock();
            node.RestoreDrops();
            if (node.sellers.Count == 0) return;
            node.dialogue = DialoguePlayback.GetOrCreate(root.gameObject, data);
            node.dialogue.BindGameplayCaption(node.GameplayCaption);
            node.pickupBanner = root.GetComponent<PickupBanner>() ?? PickupBanner.Install(root.gameObject, data);
            node.menuText = DialogueTable.Load(Path.Combine(system, "HPMenu.rus"));
            node.effects = root.gameObject.AddComponent<AudioSource>();
            node.effects.playOnAwake = false;
            node.LoadHud(data);
            node.UpdateDuelVisibility();
        }

        private void LoadCardSources(UnrealPackage game, UnrealPackage map, MapLightSettings settings)
        {
            var cardTypes = new Dictionary<string, ActorProperties>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < game.Exports.Length; i++)
            {
                var type = game.Exports[i];
                if (type.ClassIndex != 0) continue;
                string group = game.ObjectName(type.SuperIndex);
                Product product;
                if (group.Equals("BronzeCards", StringComparison.OrdinalIgnoreCase)) product = Product.Bronze;
                else if (group.Equals("SilverCards", StringComparison.OrdinalIgnoreCase)) product = Product.Silver;
                else continue;
                var spec = settings.Resolve(game, i + 1);
                if (spec.WizardCardId > 0)
                {
                    cards[spec.WizardCardId] = (product, type.Name);
                    cardTypes[type.Name] = spec;
                }
            }
            foreach (var entry in LevelActors.InLevel(map))
            {
                var spec = settings.Resolve(map, entry.ClassIndex);
                if (!spec.WizardCard && spec.Loot == null) continue;
                spec = settings.Read(entry);
                if (spec.WizardCard) AddCardSource(spec);
                if (spec.Loot == null) continue;
                foreach (string type in spec.Loot.Classes)
                    if (!string.IsNullOrEmpty(type) && cardTypes.TryGetValue(type, out var card)) AddCardSource(card);
            }
        }

        private void AddCardSource(ActorProperties data)
        {
            if (data.CardVendorStock == true && cards.ContainsKey(data.WizardCardId))
                cardSources.Add((data.WizardCardId, data.CardVendorState));
        }

        private void AssignStock()
        {
            if (assignedState == state.Current) return;
            assignedState = state.Current;
            int current = StateNumber(assignedState);
            foreach (var source in cardSources)
            {
                int after = StateNumber(source.after);
                if (after >= 0 && after <= current) state.AssignVendorCard(source.id);
            }
            if (current >= 180)
                foreach (var card in cards)
                    if (card.Value.product == Product.Silver) state.AssignVendorCard(card.Key);
        }

        private static int StateNumber(string value) =>
            value?.Length >= 3 && int.TryParse(value.Substring(value.Length - 3), out int number) ? number : -1;

        private void UpdateDuelVisibility()
        {
            if (duels == null) return;
            int current = StateNumber(state.Current);
            foreach (var seller in sellers)
                if (seller.Duel != null)
                    seller.Actor.gameObject.SetActive(seller.Data.PresentIn(state.Current) &&
                        duels.IsAvailable(seller.Rank, current, state));
        }

        internal bool HandlesBump(CharacterModel model) =>
            active != null || sellers.Exists(seller => seller.Model == model);

        internal void Contact(Collider body)
        {
            if (body && blockers.TryGetValue(body, out var seller)) seller.ContactFrame = Time.frameCount;
        }

        internal void CancelForScript()
        {
            StopAllCoroutines();
            StopPopup();
            CloseTrade();
        }

        private static int Read(Seller seller, string key, int fallback) =>
            seller.Data.VendorNumbers != null && seller.Data.VendorNumbers.TryGetValue(key, out int number) ? number : fallback;

        private static int Range(int min, int max) => min >= max ? min : (int)Random.Range((float)min, max);
        private CampaignState.VendorStock IngredientStock(Seller seller)
        {
            bool bark = seller.Product == Product.Bark;
            return state.GetVendorStock(mapName + "/" + seller.Actor.name, () =>
                bark ? Range(Read(seller, "nWBarkInventoryMin", 2), Read(seller, "nWBarkInventoryMax", 5)) :
                    Range(Read(seller, "nFMucusInventoryMin", 2), Read(seller, "nFMucusInventoryMax", 5)));
        }

        private int AvailableCard(Product product)
        {
            foreach (int id in state.VendorCards)
                if (!state.HasWizardCard(id) && cards.TryGetValue(id, out var card) && card.product == product) return id;
            return 0;
        }

        private bool InStock(Seller seller)
        {
            if (state.IsGoyle) return false;
            switch (seller.Product)
            {
                case Product.Nimbus: return !state.NimbusPurchased;
                case Product.Armor: return !state.ArmorPurchased;
                case Product.Bark:
                case Product.Mucus: return IngredientStock(seller).count > 0;
                case Product.Bronze:
                case Product.Silver: return AvailableCard(seller.Product) > 0;
                case Product.Duel: return seller.Duel != null;
                default: return false;
            }
        }

        private static int Price(Seller seller)
        {
            switch (seller.Product)
            {
                case Product.Nimbus: return Read(seller, "nPriceNimbus2001", 700);
                case Product.Armor: return Read(seller, "nPriceQArmor", 500);
                case Product.Bark: return Read(seller, "nPriceWBark", 75);
                case Product.Mucus: return Read(seller, "nPriceFMucus", 50);
                case Product.Bronze: return Range(Read(seller, "nPriceBronzeCardsMin", 120), Read(seller, "nPriceBronzeCardsMax", 230));
                case Product.Silver: return Range(Read(seller, "nPriceSilverCardsMin", 200), Read(seller, "nPriceSilverCardsMax", 300));
                default: return seller.Duel.Price;
            }
        }

        private bool ActorAvailable(Seller seller) =>
            seller.Actor.gameObject.activeInHierarchy && seller.Data.PresentIn(state.Current) &&
            seller.Model.Renderer && seller.Model.Renderer.enabled &&
            (seller.Duel != null || seller.Data.CollideActors) && !director.HoldsActor(seller.CutName);

        private void Update()
        {
            AssignStock();
            if (sellers.Count == 0) return;
            if (CampaignPauseMenu.BlocksGameplayInput) return;
            UpdateDuelVisibility();
            if (active != null)
            {
                if (director.PlayerCaptured || director.ScriptOwnsCamera || !ActorAvailable(active))
                {
                    CancelForScript();
                    return;
                }
                if (ready && Input.GetKeyDown(KeyCode.Return)) reply = 1;
                if (ready && Input.GetKeyDown(KeyCode.Backspace)) reply = -1;
                return;
            }
            if (director.PlayerCaptured || !movement.enabled || (shot && shot.Captured))
            {
                StopPopup();
                return;
            }
            if (popup != null && Time.time >= popupEnd) StopPopup();
            bool lureTick = Time.time >= nextLure;
            if (lureTick) nextLure = Time.time + .25f;
            Vector3 center = player.transform.TransformPoint(player.center);
            foreach (var seller in sellers)
            {
                if (!ActorAvailable(seller)) continue;
                Vector3 delta = seller.Actor.position - center;
                float vertical = Mathf.Abs(delta.y);
                delta.y = 0f;
                float distance = delta.magnitude;
                bool touching = seller.ContactFrame >= Time.frameCount - 1 ||
                    distance <= seller.Data.CollisionRadius + player.radius + player.skinWidth + Unit &&
                    vertical <= seller.Data.CollisionHeight + player.height * .5f &&
                    InSight(center, seller);
                bool bump = touching && !seller.Contact && player.isGrounded;
                if (!touching || player.isGrounded) seller.Contact = touching;
                if (bump)
                {
                    StopPopup();
                    if (InStock(seller)) StartCoroutine(Trade(seller));
                    else StartPopup(seller, Dialog(seller, Out), TalkAnimation());
                    return;
                }
                if (!lureTick || seller.Data.VendorLuring != true) continue;
                if (distance > (seller.Data.VendorLureDistance ?? 300) * Unit)
                {
                    seller.LureRange = false;
                    continue;
                }
                if (seller.LureRange || popup != null || !InStock(seller) ||
                    Vector3.Dot(player.transform.forward, delta) <= 0f) continue;
                Vector3 eye = center + Vector3.up * player.height * .35f;
                if (!InSight(eye, seller)) continue;
                seller.LureRange = true;
                StartPopup(seller, Dialog(seller, Lure), "wave");
            }
        }

        private static bool InSight(Vector3 origin, Seller seller) =>
            !Physics.Linecast(origin, seller.Actor.position, out var obstruction, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore) || obstruction.transform.IsChildOf(seller.Actor);

        private void StartPopup(Seller seller, string line, string animation)
        {
            popup = seller;
            restoredVendor = seller.Actor.rotation;
            Face(seller.Actor, player.transform.position);
            FaceTwin(seller);
            seller.Model.PlaySequence(animation, tween: .4f);
            popupEnd = Time.time + Say(line, out popupSpeech) + .5f;
        }

        private void StopPopup()
        {
            if (popup == null) return;
            if (popupSpeech) popupSpeech.Stop();
            RestoreFacing(popup);
            popupSpeech = null;
            popup = null;
            menuSubtitle = null;
        }

        private IEnumerator Trade(Seller seller)
        {
            active = seller;
            pickupBanner?.SetTradeBalance(state);
            int bought = 0;
            price = Price(seller);
            previousCursor = Cursor.lockState;
            previousCursorVisible = Cursor.visible;
            movement.enabled = false;
            restoredVendor = seller.Actor.rotation;
            Face(seller.Actor, player.transform.position);
            FaceTwin(seller);
            PositionCamera(seller);
            Debug.Log($"Vendor engage {seller.Actor.name} product={seller.Product} price={price} beans={state.BeanCount}");
            if (seller.Product != Product.Duel)
            {
                var harry = player.GetComponent<PlayableHarryVisual>();
                if (harry && harry.Model) harry.Model.PlaySequence("talk_question", tween: .2f);
                yield return WaitLine("PC_Hry_Vendor_07");
                offeredLine = OfferLine(seller);
                yield return WaitLine(offeredLine, seller.Model);
                if (!state.HeardVendorInstructions)
                {
                    yield return WaitLine("PC_Nar_Vendor_88");
                    state.HeardVendorInstructions = true;
                }
            }
            else
            {
                offeredLine = "WizardDuel_0006";
                yield return WaitLine(offeredLine);
            }
            while (InStock(seller))
            {
                seller.Model.PlaySequence("vendor_idle2", true, tween: .2f);
                reply = 0;
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                ready = true;
                Debug.Log($"Vendor ready {seller.Actor.name} product={seller.Product} price={price}");
                while (reply == 0) yield return null;
                ready = false;
                if (reply < 0)
                {
                    Sound("menu_sfx.ss_gui_rotatebut_0002");
                    Debug.Log($"Vendor decline {seller.Actor.name} bought={bought}");
                    yield return WaitLine(Dialog(seller, bought == 0 ? Decline : Done), seller.Model);
                    break;
                }
                Sound("menu_sfx.ss_gui_rotatebut_0003");
                if (state.BeanCount < price)
                {
                    Debug.Log($"Vendor insufficient beans {seller.Actor.name} price={price} beans={state.BeanCount}");
                    string line = seller.Product == Product.Duel ? "WizardDuel_0005" :
                        Dialog(seller, bought == 0 ? Insufficient : RanOut);
                    yield return WaitLine(line, seller.Model);
                    break;
                }
                if (seller.Duel != null)
                {
                    if (travel(new MapTransition { Name = seller.Actor.name, Destination = seller.Duel.Map,
                        OnLoadFailed = state.CancelVendorDuel }))
                    {
                        state.RemoveBeans(price);
                        state.BeginVendorDuel(seller.Rank, price);
                        Debug.Log($"Vendor purchase {seller.Actor.name} duel={seller.Duel.Map} price={price} beans={state.BeanCount}");
                    }
                    break;
                }
                seller.Model.PlaySequence("vendor_give", playbackRate: 1.4f, tween: .4f);
                yield return new WaitForSeconds(.75f);
                if (!InStock(seller) || !Deliver(seller)) break;
                bought++;
                if (!InStock(seller))
                {
                    yield return WaitLine(Dialog(seller, Done), seller.Model);
                    yield return WaitLine(Dialog(seller, Out), seller.Model);
                }
            }
            CloseTrade();
        }

        private bool Deliver(Seller seller)
        {
            int card = AvailableCard(seller.Product), serial = 0;
            CampaignState.VendorStock stock = null;
            string type;
            switch (seller.Product)
            {
                case Product.Nimbus: type = "VendorNimbusBroom"; break;
                case Product.Armor: type = "QArmor"; break;
                case Product.Bark:
                case Product.Mucus:
                    type = seller.Product == Product.Bark ? "WiggentreeBark" : "FlobberwormMucus";
                    stock = IngredientStock(seller);
                    serial = stock.sold;
                    break;
                default: type = cards[card].type; break;
            }
            Vector3 direction = (player.transform.position - seller.Actor.position).normalized;
            if (direction.sqrMagnitude < .001f) direction = seller.Actor.forward;
            Vector3 position = seller.Actor.position + direction * (seller.Data.CollisionRadius + 10f * Unit) +
                Vector3.up * (seller.Data.CollisionHeight * .5f);
            string id = $"{seller.Actor.name}/vendor/{state.Current}/{type}/{serial}";
            var drop = GetComponent<DroppedItemCheckpoint>()?.SpawnVendorItem(type, id, position, Quaternion.LookRotation(direction));
            if (!drop)
            {
                Debug.LogWarning($"Vendor could not spawn {type} from {seller.Actor.name}");
                return false;
            }
            state.RemoveBeans(price);
            if (stock != null) { stock.count--; stock.sold++; }
            if (card > 0) state.SellVendorCard(card);
            if (seller.Product == Product.Nimbus) state.NimbusPurchased = true;
            if (seller.Product == Product.Armor) state.ArmorPurchased = true;
            var order = new CampaignState.VendorDrop { map = mapName, id = id, type = type,
                card = card, x = position.x, y = position.y, z = position.z };
            state.AddVendorDrop(order);
            pending[order] = drop;
            int side = Random.Range(0, 2) == 0 ? -1 : 1;
            drop.linearVelocity = Quaternion.Euler(0f, Random.Range(45f, 100f) * side, 0f) * direction *
                Random.Range(100f * Unit, 400f * Unit);
            GetComponent<MapParticleEffects>()?.SpawnAt("Spawn_flash_2", position);
            Sound(card > 0 ? "Magic_sfx.vendor_spawn_WC" : stock != null ?
                "Magic_sfx.vendor_spawn_ingred" : "Magic_sfx.vendor_spawn_quid");
            Debug.Log($"Vendor purchase {seller.Actor.name} item={type} price={price} beans={state.BeanCount}");
            return true;
        }

        private void RestoreDrops()
        {
            state.ClearCollectedVendorDrops();
            var drops = GetComponent<DroppedItemCheckpoint>();
            if (!drops) return;
            foreach (var order in state.VendorDrops)
            {
                if (!string.Equals(order.map, mapName, StringComparison.OrdinalIgnoreCase)) continue;
                var location = new Vector3(order.x, order.y, order.z);
                var body = drops.SpawnVendorItem(order.type, order.id, location, Quaternion.identity);
                if (body) pending[order] = body;
            }
        }

        private void CloseTrade()
        {
            if (active == null) return;
            ready = false;
            pickupBanner?.SetTradeBalance(null);
            if (speech) speech.Stop();
            if (ownsShot && shot && (!director || !director.ScriptOwnsCamera)) shot.Release();
            ownsShot = false;
            RestoreFacing(active);
            if (movement && director && !director.PlayerCaptured)
            {
                movement.ResetAfterCutscene();
                movement.enabled = true;
            }
            Cursor.lockState = previousCursor;
            Cursor.visible = previousCursorVisible;
            menuSubtitle = offeredLine = null;
            active = null;
        }

        private void OnDisable()
        {
            CancelForScript();
            foreach (var entry in pending)
            {
                if (!entry.Value || !entry.Value.gameObject.activeSelf) continue;
                var location = entry.Value.position;
                if (location.y < entry.Key.y - 12f) continue;
                entry.Key.x = location.x;
                entry.Key.y = location.y;
                entry.Key.z = location.z;
            }
            state?.ClearCollectedVendorDrops();
        }

        private void PositionCamera(Seller seller)
        {
            if (!shot || shot.Captured || !shot.Capture()) return;
            ownsShot = true;
            var pose = shot.SavePose();
            Vector3 head = seller.Actor.position + Vector3.up * (seller.Data.CollisionHeight * .45f);
            Vector3 front = seller.Actor.forward;
            Vector3 position = head + (front + seller.Actor.right) * (80f * Unit) + Vector3.up * (10f * Unit);
            if (Physics.Linecast(head + front * (seller.Data.CollisionRadius + Unit), position, out var obstruction,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                position = obstruction.point - (position - head).normalized * .1f;
            pose.position = position;
            pose.target = head;
            pose.rotation = Quaternion.LookRotation(head - position);
            shot.RestorePose(pose, null, null, Time.timeAsDouble, null);
        }

        private void FaceTwin(Seller seller)
        {
            string prefix;
            if (seller.Actor.name.StartsWith("FredWeasley", StringComparison.OrdinalIgnoreCase)) prefix = "GeorgeWeasley";
            else if (seller.Actor.name.StartsWith("GeorgeWeasley", StringComparison.OrdinalIgnoreCase)) prefix = "FredWeasley";
            else return;
            var twin = sellers.Find(candidate => candidate != seller && candidate.Actor.gameObject.activeInHierarchy &&
                candidate.Actor.name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
            if (twin == null) return;
            twinActor = twin.Actor;
            restoredTwin = twinActor.rotation;
            Face(twinActor, player.transform.position);
        }

        private void RestoreFacing(Seller seller)
        {
            if (seller.Model)
            {
                seller.Actor.rotation = restoredVendor;
                if (seller.Product == Product.Duel) seller.Model.ResumeIdle();
                else seller.Model.PlaySequence("vendor_idle", true, tween: .2f);
            }
            if (twinActor) twinActor.rotation = restoredTwin;
            twinActor = null;
        }

        private static void Face(Transform actor, Vector3 target)
        {
            Vector3 horizontal = Vector3.ProjectOnPlane(target - actor.position, Vector3.up);
            if (horizontal.sqrMagnitude > .00001f) actor.rotation = Quaternion.LookRotation(horizontal);
        }

        private IEnumerator WaitLine(string line, CharacterModel model = null)
        {
            if (model) model.PlaySequence(TalkAnimation(), tween: .2f);
            float duration = Say(line, out speech);
            if (duration > 0f) yield return new WaitForSeconds(duration);
            menuSubtitle = null;
        }

        private float Say(string line, out AudioSource source)
        {
            source = null;
            if (string.IsNullOrEmpty(line)) return 0f;
            if (dialogue.TryStart(line, out source)) return source.clip.length;
            string text = TextFor(line);
            if (string.IsNullOrEmpty(text)) return 0f;
            menuSubtitle = text;
            return 3f + text.Length * .01f;
        }

        private string TextFor(string id) => string.IsNullOrEmpty(id) ? null :
            dialogue.TextFor(id) ?? (menuText.TryGet(id, out var text) ? text.Text : null);

        private string GameplayCaption() => menuSubtitle ?? (ready ? TextFor(offeredLine) : null);

        private void Sound(string name)
        {
            if (sounds) sounds.PlayAt(effects, name);
        }

        private static string TalkAnimation() =>
            Random.Range(0, 3) == 0 ? "talk_bothhands" : "talk_lhand";

        private static readonly string[] voices = { "Frd", "Grg", "Gv1", "Gv2", "Gv3", "Gv4" };
        private static readonly int[] Lure = { 1, 2, 3, 4, 5, 6 }, Bark = { 74, 48, 39, 40, 41, 42 },
            Mucus = { 8, 9, 10, 11, 12, 13 }, Bronze = { 32, 32, 33, 34, 35, 36 },
            Silver = { 47, 75, 43, 44, 45, 46 }, Insufficient = { 56, 57, 52, 53, 54, 55 },
            RanOut = { 20, 21, 22, 23, 24, 25 }, Decline = { 14, 15, 16, 17, 18, 19 },
            Done = { 26, 27, 28, 29, 30, 31 }, Out = { 85, 86, 80, 81, 82, 83 };

        private static string Dialog(Seller seller, int[] numbers) => (uint)seller.Voice < voices.Length ?
            $"PC_{voices[seller.Voice]}_Vendor_{numbers[seller.Voice]:00}" : null;

        private static string OfferLine(Seller seller)
        {
            switch (seller.Product)
            {
                case Product.Nimbus: return "PC_Frd_Vendor_37";
                case Product.Armor: return "PC_Grg_Vendor_38";
                case Product.Bark: return Dialog(seller, Bark);
                case Product.Mucus: return Dialog(seller, Mucus);
                case Product.Bronze: return Dialog(seller, Bronze);
                case Product.Silver: return Dialog(seller, Silver);
                default: return null;
            }
        }

        private void LoadHud(string data)
        {
            var menu = UnrealPackage.Open(Path.Combine(data, "Textures", "HP2_Menu.utx"));
            var decoder = new SurfaceTextures(menu);
            Texture2D Icon(string name) => BeanRoomTimer.ReadIcon(menu, decoder, name);
            left = Icon("HP2VendorBarLeft");
            right = Icon("HP2VendorBarRight");
            button = Icon("HP2ConfirmYes");
            highlight = Icon("HP2ConfirmYes_Highlight");
            var names = new[] { "HP2Nimbus2001", "HP2QuidditchArmor", "HP2VendorWBark", "HP2VendorFMucus",
                "HP2VendorBronzeCard", "HP2VendorSilverCard", "HP2VendorWizDuel" };
            for (int i = 0; i < names.Length; i++) productIcons[i] = Icon(names[i]);
        }

        private void OnDestroy()
        {
            foreach (var icon in productIcons) if (icon) Destroy(icon);
            foreach (var icon in new[] { left, right, button, highlight }) if (icon) Destroy(icon);
        }

        private void OnGUI()
        {
            if (!ready || CampaignPauseMenu.BlocksGameplayInput) return;
            float scale = Screen.height / 480f;
            hudText ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter };
            hudText.fontSize = Mathf.RoundToInt(16f * scale);
            float x = (Screen.width - 366f * scale) * .5f;
            float y = 20f * scale;
            Rect Place(float px, float py, float w, float h) => new Rect(x + px * scale, y + py * scale, w * scale, h * scale);
            void Icon(Texture2D image, float px, float py)
            {
                if (!image) return;
                // UI-HD textures keep the logical canvas of the original art: 256 for
                // the two bar halves, 128 for the buttons, 64 for product icons.
                float size = image == left || image == right ? 256f : image == button || image == highlight ? 128f : 64f;
                BeanRoomTimer.DrawIcon(Place(px, py, size, size), image);
            }
            void Choice(float py, string label, int result)
            {
                Rect rect = Place(246, py, 92, 25);
                Icon(rect.Contains(Event.current.mousePosition) ? highlight : button, 246, py);
                if (GUI.Button(rect, label, hudText)) reply = result;
            }
            Icon(left, 0, 0);
            Icon(right, 256, 0);
            Icon(productIcons[(int)active.Product], 155, 14);
            GUI.Label(Place(41, 61, 70, 26), price.ToString(CultureInfo.InvariantCulture), hudText);
            Choice(20, TextFor("Shared_Menu_0003") ?? "Yes", 1);
            Choice(54, TextFor("Shared_Menu_0004") ?? "No", -1);
        }
    }
}
