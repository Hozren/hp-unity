using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Hp2.Cutscenes;
using Hp2.Preview;
using Hp2.Spells;

namespace Hp2.Player
{
    internal sealed class CampaignDebugDraft
    {
        internal sealed class Number
        {
            internal readonly string Label;
            internal readonly int Min, Max;
            internal readonly int Original;
            internal string Text;
            internal int Value => int.Parse(Text, CultureInfo.InvariantCulture);
            internal bool Valid => int.TryParse(Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) &&
                value >= Min && value <= Max;
            internal bool Changed => !Valid || Value != Original;

            internal Number(string label, int value, int min, int max)
            {
                Label = label;
                Original = value;
                Min = Math.Min(min, value);
                Max = Math.Max(max, value);
                Set(value);
            }

            internal void Set(int value) => Text = value.ToString(CultureInfo.InvariantCulture);
        }

        internal sealed class Spell
        {
            internal readonly byte Id;
            internal readonly string Group, Name;
            internal readonly bool StoryAvailable;
            internal readonly CampaignState.SpellOverride Original;
            internal CampaignState.SpellOverride Mode;
            internal bool Available => Mode == CampaignState.SpellOverride.Enabled ||
                (Mode == CampaignState.SpellOverride.Story && StoryAvailable);

            internal Spell(CampaignState state, byte id, string group, string name, bool storyAvailable)
            {
                Id = id;
                Group = group;
                Name = name;
                StoryAvailable = storyAvailable;
                Original = Mode = state.GetSpellOverride(id);
            }
        }

        private const int StandardLimit = 1000000;
        private static readonly string[] Houses = { "Гриффиндор", "Когтевран", "Пуффендуй", "Слизерин" };
        private static readonly string[] Challenges = { "Ch1Rictusempra", "Ch2Skurge", "Ch3Diffindo", "Ch4Spongify", "Ch7Gryffindor" };
        private static readonly (byte Id, string Name)[] WandSpells =
        {
            (13, "Флипендо"), (1, "Алохомора"), (4, "Люмос"), (22, "Риктусемпра"),
            (20, "Скурдж"), (19, "Диффиндо"), (21, "Спонджифай")
        };
        private static readonly (byte Id, string Name)[] DuelSpells =
        {
            (25, "Риктусемпра"), (26, "Мимблвимбл"), (27, "Экспеллиармус")
        };

        private readonly CampaignState state;
        private readonly CutsceneDirector director;
        private readonly SnitchLesson flight;
        private readonly HashSet<int> originalCards;
        internal readonly HashSet<int> Cards;
        internal readonly Number Health, Beans, Stars, Score;
        internal readonly Number[] Potions, HousePoints, Records;
        internal readonly Spell[] Spells;
        private readonly Number[] numbers;
        private readonly bool originalInvulnerable;
        internal bool Invulnerable;
        internal int ChangedCount => numbers.Count(x => x.Changed) + Spells.Count(x => x.Mode != x.Original) +
            Cards.Count(id => !originalCards.Contains(id)) + originalCards.Count(id => !Cards.Contains(id)) +
            (Invulnerable == originalInvulnerable ? 0 : 1);
        internal Number InvalidNumber => Array.Find(numbers, x => !x.Valid);
        internal int StarTotal => director ? director.DebugStarTotal : 0;
        internal bool RunningChallenge => director && director.DebugChallengeRunning;

        internal CampaignDebugDraft(MapPreview map)
        {
            state = map.State;
            director = map.DebugSceneComponent<CutsceneDirector>();
            var duel = map.DebugSceneComponent<DuelEncounter>();
            flight = map.DebugSceneComponent<SnitchLesson>();
            bool inFlight = flight && flight.DebugFlightActive;
            Health = new Number(inFlight ? "HP в полёте" : "Здоровье", inFlight ? flight.DebugFlightHealth : state.Health,
                1, duel && duel.Active ? duel.PlayerMaxHealth : 100);
            Beans = Count("Бобы Берти Боттс", state.BeanCount, 99999);
            Potions = new[]
            {
                Count("Зелье Виггенвельд", state.WiggenwellPotions),
                Count("Кора Виггентри", state.WiggenBark),
                Count("Слизь флоббера", state.FlobberMucus),
                Count("Рог двурога", state.BicornHorns),
                Count("Шкура бумсланга", state.BoomslangSkins)
            };
            HousePoints = state.HousePoints.Select((value, i) => Count(Houses[i], value)).ToArray();
            Records = Challenges.Concat(state.ChallengeRecords.Select(record => record.level))
                .Distinct(StringComparer.OrdinalIgnoreCase).Select(level => Count(level, state.ChallengeBest(level))).ToArray();
            if (StarTotal > 0 || RunningChallenge)
            {
                Stars = Count("Собрано звёзд", director.DebugStarCount, StarTotal);
                Score = Count("Очки сейчас", director.DebugChallengeScore);
            }
            originalCards = new HashSet<int>(state.WizardCards);
            Cards = new HashSet<int>(originalCards);
            Spells = WandSpells.Select(x => new Spell(state, x.Id, "Палочка", x.Name, state.KnowsSpell(x.Id)))
                .Concat(DuelSpells.Select(x => new Spell(state, x.Id, "Дуэль", x.Name, true)))
                .Append(new Spell(state, SpellInteraction.SwordEffect, "Меч", "Снаряд меча", true)).ToArray();
            Invulnerable = originalInvulnerable = state.DebugInvulnerable;
            numbers = new[] { Health, Beans }.Concat(Potions).Concat(HousePoints).Concat(Records)
                .Concat(Stars == null ? Array.Empty<Number>() : new[] { Stars, Score }).ToArray();
        }

        private static Number Count(string label, int value, int max = StandardLimit) => new Number(label, value, 0, max);

        internal void Apply()
        {
            if (Health.Changed)
            {
                if (flight && flight.DebugFlightActive) flight.DebugFlightHealth = Health.Value;
                else state.Health = Health.Value;
            }
            if (Beans.Changed) state.SetDebugBeanCount(Beans.Value);
            if (Potions.Any(x => x.Changed))
                state.SetPotionCounts(Potions[1].Value, Potions[2].Value, Potions[0].Value, Potions[3].Value, Potions[4].Value);
            if (HousePoints.Any(x => x.Changed)) state.RestoreHousePoints(HousePoints.Select(x => x.Value).ToArray());
            foreach (var record in Records)
                if (record.Changed) state.SetChallengeBest(record.Label, record.Value);
            if (Stars != null && (Stars.Changed || Score.Changed))
                director.SetDebugChallenge(Stars.Value, Score.Value);
            foreach (int id in originalCards)
                if (!Cards.Contains(id)) state.SetDebugWizardCard(id, false);
            foreach (int id in Cards.OrderBy(x => x))
                if (!originalCards.Contains(id)) state.SetDebugWizardCard(id, true);
            foreach (var spell in Spells)
                if (spell.Mode != spell.Original) state.SetSpellOverride(spell.Id, spell.Mode);
            state.DebugInvulnerable = Invulnerable;
        }
    }
}
