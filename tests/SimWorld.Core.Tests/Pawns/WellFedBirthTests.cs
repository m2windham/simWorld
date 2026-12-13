using System.Collections.Generic;
using SimWorld.Needs;
using SimWorld.Pawns;
using SimWorld.Pawns.Generation;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using Xunit;

namespace SimWorld.Tests.Pawns
{
    /// <summary>
    /// Backlog 134: the birth roll reads how well a couple has eaten over the last season, not how full they
    /// are at the tick of the roll. A well-fed couple caught before dinner used to count as food insecure.
    /// </summary>
    public class WellFedBirthTests : ContentTestBase
    {
        public WellFedBirthTests(CoreContentFixture content) : base(content)
        {
            NameUseChecker.Clear();
            Find.FamilyManager = new FamilyManager();
        }

        private static Pawn NewAdult(Gender gender) =>
            PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, fixedGender: gender, fixedBiologicalAge: 25f));

        private static void SetMood(Pawn p, float pct)
        {
            if (p.needs?.mood != null) p.needs.mood.CurLevel = p.needs.mood.MaxLevel * pct;
        }

        /// <summary>Runs the food need's own interval for <paramref name="days"/>, holding the stomach at
        /// <paramref name="levelPct"/> before each slice, the way a person who keeps eating (or cannot) would sit.</summary>
        private static void Live(Pawn p, float levelPct, float days)
        {
            Need_Food food = p.needs!.food!;
            int slices = (int)(days * GenDate.TicksPerDay / Need.IntervalTicks);
            for (int i = 0; i < slices; i++)
            {
                food.CurLevel = food.MaxLevel * levelPct;
                food.NeedInterval();
            }
        }

        [Fact]
        public void A_person_who_keeps_eating_stays_well_fed_even_when_hungry_before_meals()
        {
            Pawn p = NewAdult(Gender.Male);
            Live(p, 0.25f, 30f); // below the 0.3 "wants to eat" line, but not urgently hungry
            Assert.Equal(1f, p.needs!.food!.WellFedShare, 3);
        }

        [Fact]
        public void A_famine_season_wears_the_share_down_and_a_fed_season_brings_it_back()
        {
            Pawn p = NewAdult(Gender.Male);
            Live(p, 0.05f, 15f);
            float afterFamine = p.needs!.food!.WellFedShare;
            Assert.InRange(afterFamine, 0.2f, 0.5f); // one season of memory: about 1/e left

            Live(p, 0.05f, 30f);
            Assert.True(p.needs.food.WellFedShare < afterFamine);

            Live(p, 0.8f, 45f);
            Assert.True(p.needs.food.WellFedShare > 0.9f, "three fed seasons should bring the body back");
        }

        [Fact]
        public void One_missed_day_barely_moves_it()
        {
            Pawn p = NewAdult(Gender.Male);
            Live(p, 0.05f, 1f);
            Assert.InRange(p.needs!.food!.WellFedShare, 0.9f, 1f);
        }

        [Fact]
        public void The_bulk_catch_up_lands_where_the_slices_do()
        {
            Pawn sliced = NewAdult(Gender.Male);
            Pawn bulk = NewAdult(Gender.Male);
            Live(sliced, 0.05f, 5f);

            bulk.needs!.food!.CurLevel = bulk.needs.food.MaxLevel * 0.05f;
            bulk.needs.food.NeedIntervalBulk(5 * GenDate.TicksPerDay);

            Assert.Equal(sliced.needs!.food!.WellFedShare, bulk.needs.food.WellFedShare, 2);
        }

        [Fact]
        public void A_couple_caught_hungry_at_the_roll_after_a_fed_season_gets_the_full_chance()
        {
            Pawn a = NewAdult(Gender.Male);
            Pawn b = NewAdult(Gender.Female);
            SetMood(a, 0.6f);
            SetMood(b, 0.6f);
            Live(a, 0.8f, 15f);
            Live(b, 0.8f, 15f);

            // The tick of the roll lands an hour before dinner: both below the old 0.5 line.
            a.needs!.food!.CurLevel = a.needs.food.MaxLevel * 0.35f;
            b.needs!.food!.CurLevel = b.needs.food.MaxLevel * 0.35f;

            Assert.Equal(FamilyManager.ComputeBirthChance(0.6f, foodSecure: true), FamilyManager.BirthChanceFor(a, b), 3);
        }

        [Fact]
        public void A_couple_full_at_the_roll_after_a_famine_season_gets_less()
        {
            Pawn a = NewAdult(Gender.Male);
            Pawn b = NewAdult(Gender.Female);
            SetMood(a, 0.6f);
            SetMood(b, 0.6f);
            Live(a, 0.8f, 15f);
            Live(b, 0.05f, 30f); // the weaker-fed partner decides

            a.needs!.food!.CurLevel = a.needs.food.MaxLevel;
            b.needs!.food!.CurLevel = b.needs.food.MaxLevel; // the harvest came in yesterday

            float chance = FamilyManager.BirthChanceFor(a, b);
            Assert.True(chance < FamilyManager.ComputeBirthChance(0.6f, foodSecure: true) * 0.8f);
            Assert.True(chance > FamilyManager.ComputeBirthChance(0.6f, foodSecure: false) * 0.99f);
        }

        [Fact]
        public void The_graded_chance_runs_from_the_famine_factor_to_the_full_chance()
        {
            float none = FamilyManager.ComputeBirthChance(0.5f, 0f);
            float half = FamilyManager.ComputeBirthChance(0.5f, 0.5f);
            float all = FamilyManager.ComputeBirthChance(0.5f, 1f);
            Assert.Equal(FamilyManager.ComputeBirthChance(0.5f, foodSecure: false), none, 5);
            Assert.Equal(FamilyManager.ComputeBirthChance(0.5f, foodSecure: true), all, 5);
            Assert.True(none < half && half < all);
            Assert.Equal(none * 1f / DemographyTuning.FoodInsecureBirthFactor, all, 4);
        }

        [Fact]
        public void The_share_survives_a_save_and_load()
        {
            Pawn p = NewAdult(Gender.Male);
            Live(p, 0.05f, 10f);
            float before = p.needs!.food!.WellFedShare;
            Assert.True(before < 0.9f);

            var holder = new PawnHolder { pawns = new List<Pawn> { p } };
            string xml = Scribe.SaveToString(holder, "game");
            PawnHolder loaded = Scribe.Load<PawnHolder>(xml, "game", out IReadOnlyList<string> errors);

            Assert.Empty(errors);
            Assert.Equal(before, loaded.pawns![0].needs!.food!.WellFedShare, 4);
        }
    }
}
