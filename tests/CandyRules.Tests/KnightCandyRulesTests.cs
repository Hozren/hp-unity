using System;
using System.Collections.Generic;
using Hp2.Cutscenes;
using Hp2.Spells;
using NUnit.Framework;

namespace CandyRules.Tests
{
    [TestFixture]
    public sealed class KnightCandyRulesTests
    {
        private static bool IsCandy(string type) =>
            type == "Jellybean" || type == "BlueJellyBean" || type == "GreenJellyBean" ||
            type == "SpottedJellyBean" || type == "GreenPurpleCheckerBean" ||
            type == "RedBlackStripeBean";

        [TestCase("Chest/0", "Chest/retry2/0")]
        [TestCase("Chest/3/7", "Chest/3/retry2/7")]
        [TestCase("Statue/1", "Statue/retry2/1")]
        [TestCase("Parent/2/Child/4", "Parent/2/Child/retry2/4")]
        public void NewRelease_SkipsCollectedWithoutChangingSlot(string id, string expected)
        {
            var taken = new HashSet<string> { id, expected.Replace("retry2", "retry1") };
            Assert.That(KnightCandyRules.FreshDropId(id, taken.Contains), Is.EqualTo(expected));
        }

        [Test]
        public void NewRelease_PreservesUnusedId()
        {
            Assert.That(KnightCandyRules.FreshDropId("Chest/1/0", _ => false), Is.EqualTo("Chest/1/0"));
        }

        [Test]
        public void EmptyPlan_AddsOneGuaranteedCandy()
        {
            var result = KnightCandyRules.EnsureAtLeastOneCandy(Array.Empty<string>(), IsCandy);
            Assert.That(result, Has.Length.EqualTo(1));
            Assert.That(result[0], Is.EqualTo(KnightCandyRules.FallbackCandy));
            Assert.That(CountCandy(result), Is.GreaterThanOrEqualTo(1));
        }

        [Test]
        public void PlanWithoutCandy_AddsOneGuaranteedCandy()
        {
            var result = KnightCandyRules.EnsureAtLeastOneCandy(new[] { "ChocolateFrog", "WizardCard" }, IsCandy);
            Assert.That(CountCandy(result), Is.EqualTo(1));
            Assert.That(result[result.Length - 1], Is.EqualTo(KnightCandyRules.FallbackCandy));
        }

        [Test]
        public void PlanWithCandy_IsNotChangedAndDoesNotAddAnExtraOne()
        {
            var planned = new[] { "Jellybean", "Jellybean" };
            var result = KnightCandyRules.EnsureAtLeastOneCandy(planned, IsCandy);
            Assert.That(result, Is.SameAs(planned));
            Assert.That(CountCandy(result), Is.EqualTo(2));
        }

        [Test]
        public void NullPlan_StillGivesOneCandy()
        {
            var result = KnightCandyRules.EnsureAtLeastOneCandy(null, IsCandy);
            Assert.That(CountCandy(result), Is.EqualTo(1));
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        [TestCase(4)]
        public void AnyAuthoredRange_AlwaysPlansAtLeastOneCandy(int authoredCount)
        {
            var planned = new string[authoredCount];
            for (int i = 0; i < planned.Length; i++) planned[i] = "Jellybean";
            var result = KnightCandyRules.EnsureAtLeastOneCandy(planned, IsCandy);
            Assert.That(CountCandy(result), Is.GreaterThanOrEqualTo(1));
        }

        [Test]
        public void NextAvailableId_SkipsIdsAlreadyCollectedInAnOldSave()
        {
            var collected = new HashSet<string>
            {
                "Knightspawn0/0", "Knightspawn0/1", "Knightspawn0/2", "Knightspawn0/3"
            };
            bool ok = KnightCandyRules.TryNextAvailableId("Knightspawn0", 0, collected.Contains, out var id, out int next);
            Assert.That(ok, Is.True);
            Assert.That(id, Is.EqualTo("Knightspawn0/4"));
            Assert.That(next, Is.EqualTo(5));
            Assert.That(collected.Contains(id), Is.False);
        }

        [Test]
        public void NextAvailableId_WithNoCollectedIds_StartsAtZero()
        {
            bool ok = KnightCandyRules.TryNextAvailableId("Knightspawn0", 0, _ => false, out var id, out int next);
            Assert.That(ok, Is.True);
            Assert.That(id, Is.EqualTo("Knightspawn0/0"));
            Assert.That(next, Is.EqualTo(1));
        }

        [Test]
        public void NextAvailableId_SkipsOnlyCollectedIds()
        {
            var collected = new HashSet<string> { "Knightspawn0/2" };
            bool ok = KnightCandyRules.TryNextAvailableId("Knightspawn0", 0, collected.Contains, out var id, out int next);
            Assert.That(ok, Is.True);
            Assert.That(id, Is.EqualTo("Knightspawn0/0"));
            Assert.That(next, Is.EqualTo(1));

            ok = KnightCandyRules.TryNextAvailableId("Knightspawn0", next, collected.Contains, out id, out next);
            Assert.That(ok, Is.True);
            Assert.That(id, Is.EqualTo("Knightspawn0/1"));
            Assert.That(next, Is.EqualTo(2));

            ok = KnightCandyRules.TryNextAvailableId("Knightspawn0", next, collected.Contains, out id, out next);
            Assert.That(ok, Is.True);
            Assert.That(id, Is.EqualTo("Knightspawn0/3"));
        }

        [Test]
        public void NoPhysicalDrop_NeedsFallbackAndStillCountsAsOneCandy()
        {
            Assert.That(KnightCandyRules.NeedsFallback(0), Is.True);
            Assert.That(KnightCandyRules.GuaranteedCandyCount(0, 1), Is.EqualTo(1));
        }

        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        [TestCase(4)]
        public void PhysicalDrops_AreKeptAndAlreadySatisfyTheMinimum(int physical)
        {
            Assert.That(KnightCandyRules.NeedsFallback(physical), Is.False);
            Assert.That(KnightCandyRules.GuaranteedCandyCount(physical, 1), Is.EqualTo(physical));
            Assert.That(KnightCandyRules.GuaranteedCandyCount(physical, 1), Is.GreaterThanOrEqualTo(1));
        }

        [Test]
        public void WorstCaseHit_EmptyPlanCollectedIdsNoSpawn_IsStillAtLeastOneCandy()
        {
            var planned = KnightCandyRules.EnsureAtLeastOneCandy(Array.Empty<string>(), IsCandy);
            var collected = new HashSet<string> { "Knightspawn0/0", "Knightspawn0/1" };
            int physical = 0;
            foreach (string type in planned)
            {
                if (!IsCandy(type)) continue;
                if (KnightCandyRules.TryNextAvailableId("Knightspawn0", 0, collected.Contains, out _, out _))
                {
                    // Simulate a physical spawn failure for this hit.
                    continue;
                }
            }
            int guaranteed = KnightCandyRules.GuaranteedCandyCount(physical,
                KnightCandyRules.NeedsFallback(physical) ? 1 : 0);
            Assert.That(guaranteed, Is.GreaterThanOrEqualTo(1));
        }

        [TestCase("GState000", 0)]
        [TestCase("GState010", 3)]
        [TestCase("GState095", 15)]
        [TestCase("GState180", 26)]
        public void DebugStoryState_GrantsCanonicalTransitionCount(string state, int expected)
        {
            Assert.That(StoryStateProgress.TransitionsFor(state), Is.EqualTo(expected));
        }

        [Test]
        public void GState180_GivesTwentySixBeansAndTwentySixAttempts()
        {
            int transitions = StoryStateProgress.TransitionsFor("GState180");
            Assert.That(transitions, Is.EqualTo(26));
            Assert.That(transitions, Is.GreaterThan(2),
                "At GState180 a knight must have more than just its two base lives.");
        }

        private static int CountCandy(IEnumerable<string> items)
        {
            int count = 0;
            foreach (string item in items)
                if (IsCandy(item)) count++;
            return count;
        }
    }
}
