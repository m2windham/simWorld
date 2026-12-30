using System;
using System.Collections.Generic;
using SimWorld.Director;
using SimWorld.Pawns;
using SimWorld.Pawns.Generation;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using Xunit;

namespace SimWorld.Tests.Pawns
{
    /// <summary>
    /// What the chronicle says shaped a life that ended in old age (lane L1, Dec 30). Hunger moves the hidden lifespan
    /// a hundredth of a day every food interval it lasts, and each call was its own entry: after a famine an old woman's
    /// death read "Death: Bronwen (hunger (0d); hunger (0d); hunger (0d); ...)" (militarist seed 99, day 480). Now each
    /// reason keeps one running total, and the line says it in plain words.
    /// </summary>
    [Collection("GlobalDefs")]
    public class LifespanChronicleTests : ContentTestBase
    {
        public LifespanChronicleTests(CoreContentFixture content) : base(content)
        {
        }

        private static Pawn NewAdult(float age = 30f) =>
            PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, fixedBiologicalAge: age));

        private sealed class PawnHolder : IExposable
        {
            public Pawn? pawn;
            public void ExposeData() => Scribe_Deep.Look(ref pawn, "pawn");
        }

        /// <summary>Food intervals of hunger that cost <paramref name="days"/> of life at the tuned rate.</summary>
        private static int IntervalsCosting(float days) => (int)Math.Round(days / DemographyTuning.StarvationLifespanPenaltyDays);

        /// <summary>Hunger a food interval at a time, as <c>Pawn.Notify_StarvationInterval</c> calls it.</summary>
        private static void Famine(Pawn pawn, int intervals)
        {
            for (int i = 0; i < intervals; i++)
            {
                pawn.ageTracker.AdjustLifespan(-DemographyTuning.StarvationLifespanPenaltyDays, "hunger");
            }
        }

        [Fact]
        public void A_famine_reads_as_one_line_of_what_hunger_cost()
        {
            Pawn pawn = NewAdult();
            Famine(pawn, IntervalsCosting(GenDate.DaysPerYear));

            string described = pawn.ageTracker.DescribeLifespanForChronicle();

            Assert.Equal("hunger cost a year", described);
            Assert.DoesNotContain("0d", described);
        }

        [Fact]
        public void Hunger_too_short_to_cost_a_day_says_nothing()
        {
            Pawn pawn = NewAdult();
            Famine(pawn, IntervalsCosting(0.5f));

            Assert.Equal("", pawn.ageTracker.DescribeLifespanForChronicle());
        }

        [Fact]
        public void A_gene_is_named_by_its_label_not_its_def()
        {
            Pawn pawn = NewAdult();
            Assert.Equal("", pawn.ageTracker.DescribeLifespanForChronicle());
            pawn.ageTracker.AdjustLifespan(10f * GenDate.DaysPerYear, "gene:Gene_Longevity");
            Famine(pawn, IntervalsCosting(8f));

            string described = pawn.ageTracker.DescribeLifespanForChronicle();

            Assert.Equal("longevity added 10 years; hunger cost 8 days", described);
            Assert.DoesNotContain("gene:", described);
        }

        [Theory]
        [InlineData(1f, "a day")]
        [InlineData(4.4f, "4 days")]
        [InlineData(15f, "a season")]
        [InlineData(32f, "2 seasons")]
        [InlineData(45f, "3 seasons")]
        [InlineData(53f, "a year")]
        [InlineData(60f, "a year")]
        [InlineData(90f, "2 years")]
        [InlineData(600f, "10 years")]
        public void A_span_of_days_reads_in_the_calendar_s_words(float days, string words)
        {
            Assert.Equal(words, Pawn_AgeTracker.Span(days));
        }

        [Fact]
        public void An_old_age_death_after_a_famine_is_chronicled_in_plain_words()
        {
            Find.Storyteller = new Storyteller();
            Pawn pawn = NewAdult();
            Famine(pawn, IntervalsCosting(GenDate.DaysPerYear));
            pawn.ageTracker.DebugSetAge(500f);

            Find.FamilyManager.ProcessDeathsFromAge(new List<Pawn> { pawn });

            ChronicleEntry entry = Assert.Single(Find.Storyteller.Chronicle, e => e.deathCause == DeathCause.Age);
            Assert.Equal(pawn.Label + " (old age; hunger cost a year)", entry.targetLabel);
        }

        [Fact]
        public void Hunger_counts_only_the_days_it_really_took()
        {
            Pawn pawn = NewAdult();
            pawn.ageTracker.AdjustLifespan(-1000f * GenDate.DaysPerYear, "hunger");
            string pinned = pawn.ageTracker.DescribeLifespanForChronicle();
            Assert.DoesNotContain("1000 years", pinned);

            Famine(pawn, IntervalsCosting(GenDate.DaysPerYear));
            pawn.ageTracker.AdjustLifespan(float.NaN, "hunger");

            Assert.Equal(pinned, pawn.ageTracker.DescribeLifespanForChronicle());
        }

        [Fact]
        public void The_totals_survive_a_save_and_a_load()
        {
            Pawn pawn = NewAdult();
            Famine(pawn, IntervalsCosting(GenDate.DaysPerYear));
            string xml = Scribe.SaveToString(new PawnHolder { pawn = pawn }, "game");

            PawnHolder loaded = Scribe.Load<PawnHolder>(xml, "game", out IReadOnlyList<string> errors);
            Assert.Empty(errors);
            Famine(loaded.pawn!, IntervalsCosting(GenDate.DaysPerYear));

            Assert.Equal("hunger cost 2 years", loaded.pawn!.ageTracker.DescribeLifespanForChronicle());
        }

        [Fact]
        public void A_save_from_before_the_totals_reads_its_entries_back_and_folds_them()
        {
            Pawn pawn = NewAdult();
            pawn.ageTracker.AdjustLifespan(-1f, "hunger");
            string xml = Scribe.SaveToString(new PawnHolder { pawn = pawn }, "game");
            int start = xml.IndexOf("<lifespanAdjustmentReasons>", System.StringComparison.Ordinal);
            int end = xml.IndexOf("</lifespanAdjustmentDays>", System.StringComparison.Ordinal);
            Assert.True(start >= 0 && end > start, "the save should hold both lists");
            string legacy = xml.Substring(0, start)
                + "<lifespanAdjustmentReasons><li>hunger (-20d)</li><li>hunger (-10d)</li><li>hunger (0d)</li></lifespanAdjustmentReasons>"
                + xml.Substring(end + "</lifespanAdjustmentDays>".Length);

            PawnHolder loaded = Scribe.Load<PawnHolder>(legacy, "game", out IReadOnlyList<string> errors);

            Assert.Empty(errors);
            Assert.Equal("hunger cost 2 seasons", loaded.pawn!.ageTracker.DescribeLifespanForChronicle());
        }
    }
}
