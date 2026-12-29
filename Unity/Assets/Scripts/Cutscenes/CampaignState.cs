using System;
using System.Collections.Generic;
using System.IO;

namespace Hp2.Cutscenes
{
    public sealed class CampaignState
    {
        private readonly Dictionary<string, string> states =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        // Harry's initial spellbook: Alohomora, Lumos and Flipendo (Engine.ESpellType).
        private readonly HashSet<byte> spells = new HashSet<byte> { 1, 4, 13 };
        public bool KnowsSpell(byte type) { return spells.Contains(type); }
        public void LearnSpell(byte type) { if (type != 0) spells.Add(type); }
        public byte[] LearnedSpells => new List<byte>(spells).ToArray();

        internal enum SpellOverride { Story, Enabled, Disabled }
        private Dictionary<byte, SpellOverride> debugSpells;
        internal bool DebugInvulnerable { get; set; }

        internal SpellOverride GetSpellOverride(byte type) =>
            debugSpells != null && debugSpells.TryGetValue(type, out var value) ? value : SpellOverride.Story;

        internal void SetSpellOverride(byte type, SpellOverride value)
        {
            if (value == SpellOverride.Story) debugSpells?.Remove(type);
            else (debugSpells ??= new Dictionary<byte, SpellOverride>())[type] = value;
        }

        internal bool CanPlayerCast(byte type, bool availableInStory) => GetSpellOverride(type) switch
        {
            SpellOverride.Enabled => true,
            SpellOverride.Disabled => false,
            _ => availableInStory
        };

        internal bool SpellBookCheckBypassed { get; set; }

        internal bool CanCastWandSpell(byte type) =>
            CanPlayerCast(type, KnowsSpell(type) || (SpellBookCheckBypassed && type is 1 or 4 or 13 or 19 or 20 or 21 or 22));

        internal void CarryDebugOverridesFrom(CampaignState previous)
        {
            debugSpells = previous.debugSpells;
            DebugInvulnerable = previous.DebugInvulnerable;
        }

        private readonly HashSet<string> pickedBeans = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public int QuidditchMatchIndex { get; set; }
        [Serializable] public struct QuidditchResult
        {
            public int gryffindor, opponent;
            public bool won;
        }
        private readonly QuidditchResult[] matches = new QuidditchResult[6];
        internal QuidditchResult[] QuidditchResults => (QuidditchResult[])matches.Clone();
        internal void RestoreQuidditch(QuidditchResult[] results)
        {
            if (results != null) Array.Copy(results, matches, Math.Min(results.Length, matches.Length));
        }
        internal void RecordQuidditch(int index, int gryffindor, int opponent, bool won)
        {
            var old = matches[index];
            AwardGryffindorPoints(Math.Max(gryffindor-opponent,0) - Math.Max(old.gryffindor-old.opponent,0));
            matches[index] = new QuidditchResult { gryffindor=gryffindor, opponent=opponent, won=won };
        }
        private int spentBeans;
        internal int SpentBeans => spentBeans;
        public int BeanCount => Math.Max(0, pickedBeans.Count - spentBeans);
        public string[] PickedBeans => new List<string>(pickedBeans).ToArray();
        public bool HasBean(string id) => pickedBeans.Contains(id);
        public bool PickUpBean(string id) => !string.IsNullOrEmpty(id) && pickedBeans.Add(id);
        internal int RemoveBeans(int count)
        {
            int removed = Math.Min(Math.Max(0, count), BeanCount);
            spentBeans += removed;
            return removed;
        }
        private int scriptBeans;
        internal void AddBeans(int count)
        {
            for (int i = 0; i < count; i++)
                while (!pickedBeans.Add("__script_bean_" + scriptBeans++)) { }
        }

        internal void SetDebugBeanCount(int count)
        {
            int difference = count - BeanCount;
            if (difference < 0) RemoveBeans(-difference);
            else if (difference > 0)
            {
                int refund = Math.Min(difference, spentBeans);
                spentBeans -= refund;
                AddBeans(difference - refund);
            }
        }

        // Per-source respawn data for chests and bean-producing knight spawners.
        // Generation gives every restocked batch fresh pickup IDs; ready ticks are UTC
        // so the cooldown continues across map changes and save/load.
        [Serializable]
        internal sealed class CandySource
        {
            public string key;
            public int generation;
            public long readyTicksUtc;
        }

        private readonly Dictionary<string, int> candyGenerations =
            new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, long> candyReadyTicks =
            new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        private int knightAttempts;

        internal int KnightAttempts => knightAttempts;
        internal void AddKnightAttempts(int count)
        {
            if (count > 0) knightAttempts += count;
        }
        internal bool TakeKnightAttempt()
        {
            if (knightAttempts <= 0) return false;
            knightAttempts--;
            return true;
        }
        internal void RestoreKnightAttempts(int count) => knightAttempts = Math.Max(0, count);

        internal void GrantDebugStoryRewards()
        {
            int transitions = StoryStateProgress.TransitionsFor(Current);
            for (int i = 0; i < transitions; i++) AddBeans(1);
            AddKnightAttempts(transitions);
            Hp2.Preview.PickupBanner.Current?.Show(Hp2.Preview.PickupBanner.Kind.Beans, BeanCount);
            UnityEngine.Debug.Log($"Debug story state {Current}: granted {transitions} beans and {transitions} knight attempts");
        }

        internal int GetCandyGeneration(string key) =>
            !string.IsNullOrEmpty(key) && candyGenerations.TryGetValue(key, out int value) ? value : 0;

        internal void SetCandyGeneration(string key, int value)
        {
            if (string.IsNullOrEmpty(key)) return;
            if (value > 0) candyGenerations[key] = value;
            else candyGenerations.Remove(key);
        }

        internal long GetCandyReadyTicks(string key) =>
            !string.IsNullOrEmpty(key) && candyReadyTicks.TryGetValue(key, out long value) ? value : 0L;

        internal void SetCandyReadyTicks(string key, long ticksUtc)
        {
            if (string.IsNullOrEmpty(key)) return;
            if (ticksUtc > 0) candyReadyTicks[key] = ticksUtc;
            else candyReadyTicks.Remove(key);
        }

        internal CandySource[] CaptureCandies()
        {
            var keys = new SortedSet<string>(candyGenerations.Keys, StringComparer.OrdinalIgnoreCase);
            keys.UnionWith(candyReadyTicks.Keys);
            var result = new List<CandySource>();
            foreach (string key in keys)
                result.Add(new CandySource { key = key, generation = GetCandyGeneration(key),
                    readyTicksUtc = GetCandyReadyTicks(key) });
            return result.ToArray();
        }

        internal void RestoreCandies(CandySource[] saved)
        {
            candyGenerations.Clear();
            candyReadyTicks.Clear();
            if (saved == null) return;
            foreach (var row in saved)
            {
                if (row == null || string.IsNullOrEmpty(row.key)) continue;
                SetCandyGeneration(row.key, row.generation);
                SetCandyReadyTicks(row.key, row.readyTicksUtc);
            }
        }

        [Serializable]
        internal sealed class VendorStock
        {
            public string key, gameState;
            public int count, sold;
        }

        [Serializable]
        internal sealed class VendorDrop
        {
            public string map, id, type;
            public int card;
            public float x, y, z;
            internal VendorDrop Copy() => (VendorDrop)MemberwiseClone();
        }

        private readonly Dictionary<string, VendorStock> vendorStock = new Dictionary<string, VendorStock>(StringComparer.OrdinalIgnoreCase);
        private readonly SortedSet<int> vendorCards = new SortedSet<int>();
        private readonly List<VendorDrop> vendorDrops = new List<VendorDrop>();
        internal IEnumerable<int> VendorCards => vendorCards;
        internal IEnumerable<VendorDrop> VendorDrops => vendorDrops;
        internal bool HeardVendorInstructions { get; set; }
        internal bool NimbusPurchased { get; set; }
        internal bool ArmorPurchased { get; set; }
        internal bool HasNimbus { get; set; }
        internal bool HasArmor { get; set; }
        internal int DuelRank { get; private set; } = 1;
        internal int DuelOpponent { get; private set; }
        internal int DuelStake { get; private set; }
        internal bool DuelPayoutPending { get; private set; }

        internal VendorStock GetVendorStock(string key, Func<int> openingStock)
        {
            if (!vendorStock.TryGetValue(key, out var stock) || stock.gameState != Current)
            {
                stock = new VendorStock { key = key, gameState = Current, count = openingStock() };
                vendorStock[key] = stock;
            }
            return stock;
        }

        internal void AssignVendorCard(int id)
        {
            if (id > 0 && !HasWizardCard(id) && !vendorDrops.Exists(drop => drop.card == id)) vendorCards.Add(id);
        }
        internal void SellVendorCard(int id) => vendorCards.Remove(id);
        internal void AddVendorDrop(VendorDrop drop) => vendorDrops.Add(drop);
        internal void ClearCollectedVendorDrops() => vendorDrops.RemoveAll(drop =>
            (drop.card > 0 && HasWizardCard(drop.card)) || HasPotionIngredientPickup(drop.map + "/" + drop.id) ||
            (drop.type == "VendorNimbusBroom" && HasNimbus) || (drop.type == "QArmor" && HasArmor));

        internal void BeginVendorDuel(int opponent, int stake)
        {
            DuelOpponent = opponent;
            DuelStake = stake;
            DuelPayoutPending = false;
        }

        internal void CancelVendorDuel()
        {
            if (DuelOpponent <= 0) return;
            spentBeans = Math.Max(0, spentBeans - DuelStake);
            DuelOpponent = DuelStake = 0;
            DuelPayoutPending = false;
        }

        internal void FinishVendorDuel(bool won)
        {
            if (won && DuelOpponent == DuelRank) DuelRank++;
            DuelPayoutPending = won && DuelOpponent > 0;
            DuelOpponent = 0;
            if (!DuelPayoutPending) DuelStake = 0;
        }

        internal int TakeDuelPayout(int scripted)
        {
            if (!DuelPayoutPending) return scripted;
            DuelPayoutPending = false;
            int payout = DuelStake * 2;
            DuelStake = 0;
            return payout;
        }

        [Serializable]
        internal sealed class VendorSave
        {
            public int spentBeans, duelRank, duelOpponent, duelStake;
            public bool instructions, nimbusPurchased, armorPurchased, nimbus, armor, duelPayoutPending;
            public VendorStock[] stock;
            public int[] cards;
            public VendorDrop[] drops;
        }

        internal VendorSave CaptureVendors() => new VendorSave
        {
            spentBeans = spentBeans, duelRank = DuelRank, duelOpponent = DuelOpponent, duelStake = DuelStake,
            instructions = HeardVendorInstructions, nimbusPurchased = NimbusPurchased, armorPurchased = ArmorPurchased,
            nimbus = HasNimbus, armor = HasArmor, duelPayoutPending = DuelPayoutPending,
            stock = new List<VendorStock>(vendorStock.Values).ConvertAll(s => new VendorStock
                { key = s.key, gameState = s.gameState, count = s.count, sold = s.sold }).ToArray(),
            cards = new List<int>(vendorCards).ToArray(),
            drops = vendorDrops.ConvertAll(drop => drop.Copy()).ToArray()
        };

        internal void RestoreVendors(VendorSave save)
        {
            if (save == null) return;
            spentBeans = Math.Max(0, Math.Min(save.spentBeans, pickedBeans.Count));
            DuelRank = Math.Max(1, save.duelRank);
            DuelOpponent = save.duelOpponent;
            DuelStake = save.duelStake;
            DuelPayoutPending = save.duelPayoutPending;
            HeardVendorInstructions = save.instructions;
            NimbusPurchased = save.nimbusPurchased;
            ArmorPurchased = save.armorPurchased;
            HasNimbus = save.nimbus;
            HasArmor = save.armor;
            if (save.stock != null)
                foreach (var stock in save.stock)
                    if (stock != null && !string.IsNullOrEmpty(stock.key)) vendorStock[stock.key] = new VendorStock
                        { key = stock.key, gameState = stock.gameState, count = stock.count, sold = stock.sold };
            if (save.cards != null) vendorCards.UnionWith(save.cards);
            if (save.drops != null)
                foreach (var drop in save.drops)
                    if (drop != null && !string.IsNullOrEmpty(drop.id) && !string.IsNullOrEmpty(drop.type))
                        vendorDrops.Add(drop.Copy());
            ClearCollectedVendorDrops();
        }

        private readonly HashSet<string> ingredientPickups = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public string[] IngredientPickups => new List<string>(ingredientPickups).ToArray();
        public int BicornHorns { get; private set; }
        public int BoomslangSkins { get; private set; }
        public bool IsGoyle { get; internal set; }
        internal bool CollectPolyjuiceIngredient(string key, bool boomslang)
        {
            if (!ingredientPickups.Add(key)) return false;
            if (boomslang) BoomslangSkins++;
            else BicornHorns++;
            return true;
        }
        public int WiggenBark { get; private set; }
        public int FlobberMucus { get; private set; }
        public int WiggenwellPotions { get; private set; }
        internal bool FinishWiggenwellDrink()
        {
            if (WiggenwellPotions == 0) return false;
            WiggenwellPotions--;
            Health = Math.Min(100, Health + 100);
            return true;
        }

        internal bool DrinkWiggenwell(int currentHealth, out int restored)
        {
            restored = currentHealth;
            if (WiggenwellPotions == 0 || currentHealth >= 100) return false;
            WiggenwellPotions--;
            restored = Math.Min(100, currentHealth + 100);
            return true;
        }
        public bool HasPotionIngredientPickup(string id) => ingredientPickups.Contains(id);

        public bool PickUpPotionIngredient(string id, bool bark)
        {
            if (string.IsNullOrEmpty(id) || !ingredientPickups.Add(id)) return false;
            if (bark) WiggenBark++;
            else FlobberMucus++;
            return true;
        }

        public bool MixWiggenwellPotion()
        {
            if (WiggenBark == 0 || FlobberMucus == 0) return false;
            WiggenBark--;
            FlobberMucus--;
            WiggenwellPotions++;
            return true;
        }

        public void RestorePotions(string[] pickups, int bark, int mucus, int potions, int horns = 0, int skins = 0)
        {
            ingredientPickups.Clear();
            if (pickups != null) ingredientPickups.UnionWith(pickups);
            SetPotionCounts(bark, mucus, potions, horns, skins);
        }

        internal void SetPotionCounts(int bark, int mucus, int potions, int horns, int skins)
        {
            BoomslangSkins = Math.Max(0, skins);
            BicornHorns = Math.Max(0, horns);
            WiggenBark = Math.Max(0, bark);
            FlobberMucus = Math.Max(0, mucus);
            WiggenwellPotions = Math.Max(0, potions);
        }

        private readonly SortedSet<int> wizardCards = new SortedSet<int>();
        private readonly List<int> wizardCardOrder = new List<int>();
        public int[] WizardCards => new List<int>(wizardCards).ToArray();
        internal IReadOnlyList<int> WizardCardOrder => wizardCardOrder;
        internal int[] CaptureWizardCardOrder() => wizardCardOrder.ToArray();
        public bool HasWizardCard(int id) => wizardCards.Contains(id);
        public bool PickUpWizardCard(int id)
        {
            if (id <= 0 || !wizardCards.Add(id)) return false;
            wizardCardOrder.Add(id);
            return true;
        }

        internal void SetDebugWizardCard(int id, bool owned)
        {
            if (owned) PickUpWizardCard(id);
            else if (wizardCards.Remove(id)) wizardCardOrder.Remove(id);
        }

        public void RestoreInventory(byte[] learned, string objective, string[] beans = null, int[] cards = null)
        {
            if (learned != null)
                foreach (byte spell in learned) LearnSpell(spell);
            if (beans != null) foreach (var bean in beans) PickUpBean(bean);
            if (cards != null) foreach (int id in cards) PickUpWizardCard(id);
            ObjectiveId = objective;
        }

        // Inventory order: Gryffindor, Ravenclaw, Hufflepuff, Slytherin.
        private readonly int[] housePoints = new int[4];
        internal void AwardGryffindorPoints(int amount) => housePoints[0] += amount;
        public int[] HousePoints => (int[])housePoints.Clone();
        public void RestoreHousePoints(int[] saved)
        {
            if (saved?.Length == housePoints.Length) Array.Copy(saved, housePoints, housePoints.Length);
        }

        private static readonly int[,] transitionAwards =
        {
            {15,50,15,50,40,80}, {35,70,40,75,60,110}, {50,70,50,70,70,130},
            {100,150,80,160,190,230}, {50,130,20,40,40,70}, {160,220,160,220,180,250}
        };

        private bool UpdateHousePoints(string transition)
        {
            int row = transition.Length == 1 ? char.ToUpperInvariant(transition[0]) - 'A' : -1;
            if (row >= 0 && row < transitionAwards.GetLength(0))
            {
                for (int house = 1; house < housePoints.Length; house++)
                {
                    int column = (house - 1) * 2;
                    housePoints[house] += (int)UnityEngine.Random.Range((float)transitionAwards[row,column], transitionAwards[row,column + 1]);
                }
            }
            // StatusGroupHousePoints also resolves ties when the original script supplies G or a later letter.
            if (Array.TrueForAll(housePoints, points => points == 0)) return true;
            for (int house = 1; house < housePoints.Length; house++)
            {
                while (housePoints[house] > 0 && Tied(house)) housePoints[house]--;
                while (Tied(house)) housePoints[house]++;
            }
            return true;
        }

        private bool Tied(int house)
        {
            for (int other = 0; other < housePoints.Length; other++)
                if (other != house && housePoints[other] == housePoints[house]) return true;
            return false;
        }

        [Serializable]
        public sealed class ChallengeRecord
        {
            public string level;
            public int score;
        }
        private readonly Dictionary<string, ChallengeRecord> records = new Dictionary<string, ChallengeRecord>(StringComparer.OrdinalIgnoreCase);
        public ChallengeRecord[] ChallengeRecords => new List<ChallengeRecord>(records.Values).ToArray();
        internal int ChallengeBest(string level) => records.TryGetValue(level, out var record) ? record.score : 0;
        internal void RecordChallenge(string level, int score)
        {
            if (score > ChallengeBest(level)) SetChallengeBest(level, score);
        }
        internal void SetChallengeBest(string level, int score)
        {
            if (score > 0) records[level] = new ChallengeRecord { level = level, score = score };
            else records.Remove(level);
        }
        public void RestoreChallenges(ChallengeRecord[] saved)
        {
            if (saved != null) foreach (var item in saved)
                if (item != null && !string.IsNullOrEmpty(item.level)) RecordChallenge(item.level, item.score);
        }
        public string Current { get; private set; }
        public int Health { get; internal set; } = 100;
        private readonly HashSet<string> healthPickups = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        internal string[] HealthPickups => new List<string>(healthPickups).ToArray();

        internal bool HasHealthPickup(string id) => healthPickups.Contains(id);

        internal bool PickUpHealth(string id, int amount)
        {
            if (amount <= 0 || string.IsNullOrEmpty(id) || !healthPickups.Add(id)) return false;
            Health += Math.Min(amount, Math.Max(0, 100 - Health));
            return true;
        }

        internal void RestoreHealthPickups(string[] ids)
        {
            healthPickups.Clear();
            if (ids != null) healthPickups.UnionWith(ids);
        }
        public string ObjectiveId { get; private set; }
        public IEnumerable<string> ValidStates => states.Values;

        public CampaignState(string frontEndIni, string initialState = "GState000")
        {
            bool levelSelect = false;
            foreach (var raw in File.ReadLines(frontEndIni))
            {
                string line = raw.Trim();
                if (line.StartsWith("["))
                    levelSelect = line.Equals("[FrontEndLevelSelect]", StringComparison.OrdinalIgnoreCase);
                if (!levelSelect || !line.StartsWith("ValidGStates=", StringComparison.OrdinalIgnoreCase))
                    continue;
                string value = line.Substring("ValidGStates=".Length).Trim();
                states.Add(value, value);
            }
            if (!states.TryGetValue(initialState, out var current))
                throw new InvalidDataException("Unknown initial campaign state " + initialState);
            Current = current;
        }

        public static bool InLevelGroup(string group, string atLoad)
        {
            if (string.IsNullOrEmpty(group)) return true;
            bool hasState = false;
            foreach (string item in group.Split(','))
            {
                string name = item.Trim();
                if (name.Length != 9 || !name.StartsWith("GState", StringComparison.OrdinalIgnoreCase) ||
                    !char.IsDigit(name[6]) || !char.IsDigit(name[7]) || !char.IsDigit(name[8])) continue;
                if (name.Equals(atLoad, StringComparison.OrdinalIgnoreCase)) return true;
                hasState = true;
            }
            return !hasState;
        }

        public bool TryExecute(string command, ISet<string> cues = null, string playerName = "Harry",
            bool awardGStateRewards = true)
        {
            var parts = command.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            bool playerCommand = parts.Length > 0 && (parts[0].Equals(playerName, StringComparison.OrdinalIgnoreCase) ||
                parts[0].Equals("Harry", StringComparison.OrdinalIgnoreCase));
            if (cues != null && parts.Length == 4 && parts[0].Equals("If", StringComparison.OrdinalIgnoreCase) &&
                parts[2].Equals("Cue", StringComparison.OrdinalIgnoreCase))
            {
                int house;
                switch (parts[1].ToLowerInvariant())
                {
                    case "isgryffindorahead": house = 0; break;
                    case "isravenclawahead": house = 1; break;
                    case "ishufflepuffahead": house = 2; break;
                    case "isslytherinahead": house = 3; break;
                    default: return false;
                }
                // StatusGroupHousePoints.IsHouseAhead compares strictly in this order.
                int winner = 0;
                for (int i = 3; i > 0; i--)
                    if (housePoints[i] > housePoints[winner]) winner = i;
                if (winner == house) cues.Add(parts[3]);
                return true;
            }
            if (parts.Length == 2 && playerCommand &&
                parts[1].Equals("PutGryffInLead", StringComparison.OrdinalIgnoreCase))
            {
                // The first ceremony orders Ravenclaw, Hufflepuff, Slytherin, then Gryffindor.
                foreach (int house in new[] { 2, 3, 0 })
                {
                    int lower = house == 0 ? 3 : house - 1;
                    if (housePoints[house] <= housePoints[lower])
                        housePoints[house] = housePoints[lower] + (int)UnityEngine.Random.Range(1f, 10f);
                }
                return true;
            }
            if (parts.Length == 2 && parts[1].Equals("Housepoints", StringComparison.OrdinalIgnoreCase) &&
                (parts[0].Equals("Capture", StringComparison.OrdinalIgnoreCase) ||
                 parts[0].Equals("Release", StringComparison.OrdinalIgnoreCase))) return true;
            if (parts.Length == 3 && parts[0].Equals("Housepoints", StringComparison.OrdinalIgnoreCase) &&
                parts[1].Equals("UpdateHousepoints", StringComparison.OrdinalIgnoreCase)) return UpdateHousePoints(parts[2]);
            if ((parts.Length == 1 || parts.Length == 2) && parts[0].Equals("SetObjectiveId", StringComparison.OrdinalIgnoreCase))
            {
                ObjectiveId = parts.Length == 2 ? parts[1] : null;
                UnityEngine.Debug.Log("Campaign objective " + ObjectiveId);
                return true;
            }
            if (parts.Length == 2 && playerCommand &&
                parts[1].Equals("GiveHermioneBicorn", StringComparison.OrdinalIgnoreCase))
            {
                BicornHorns = Math.Max(0, BicornHorns - 1);
                return true;
            }
            if (parts.Length == 2 && playerCommand &&
                parts[1].Equals("GiveHermioneBoomslang", StringComparison.OrdinalIgnoreCase))
            {
                BoomslangSkins = Math.Max(0, BoomslangSkins - 1);
                return true;
            }
            if (parts.Length != 3 || !playerCommand ||
                !parts[1].Equals("ChangeGameState", StringComparison.OrdinalIgnoreCase))
                return false;
            string state;
            if (!states.TryGetValue(parts[2], out state))
                throw new InvalidDataException("Unknown campaign state " + parts[2]);
            bool changed = !string.Equals(Current, state, StringComparison.OrdinalIgnoreCase);
            string previous = Current;
            Current = state;
            if (changed && awardGStateRewards)
            {
                AddBeans(1);
                AddKnightAttempts(1);
                Hp2.Preview.PickupBanner.Current?.Show(Hp2.Preview.PickupBanner.Kind.Beans, BeanCount);
                UnityEngine.Debug.Log($"GState {previous} -> {state}: +1 bean, +1 knight attempt, " +
                    $"beans={BeanCount}, attempts={KnightAttempts}");
            }
            return true;
        }

    }
}
