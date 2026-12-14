using System.Collections.Generic;

using SimWorld.Defs;
using SimWorld.Economy;
using SimWorld.Pawns;
using SimWorld.Pawns.Generation;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.World;

using Xunit;

namespace SimWorld.Tests.Economy
{
    /// <summary>
    /// The preventive check: a farming town with nothing put by has fewer children, though nobody in it is hungry
    /// yet (<see cref="PreventiveCheck"/>). English parish registers show baptisms falling, and marriages put off, the
    /// year after a harvest failure in parishes where nobody starved; a foraging band, which stores nothing, is not
    /// touched. Pinned here: the factor is gentle and never zero, it follows a season of the stores and not one day,
    /// a town that holds its larder reads exactly 1, the band's first age is exempt, and the birth roll uses it.
    /// </summary>
    [Collection("GlobalDefs")]
    public class PreventiveCheckTests : ContentTestBase
    {
        public PreventiveCheckTests(CoreContentFixture content) : base(content)
        {
            Find.God = new global::SimWorld.God.GodManager();
            Find.FamilyManager = new FamilyManager();
            NameUseChecker.Clear();
        }

        private static void SeedForSetup(ResearchProjectDef project)
        {
            if (project.IsFinished) return;
            if (project.prerequisites != null) foreach (ResearchProjectDef p in project.prerequisites) SeedForSetup(p);
            if (project.hiddenPrerequisites != null) foreach (ResearchProjectDef p in project.hiddenPrerequisites) SeedForSetup(p);
            Find.ResearchManager.SetProjectFinishedForSetup(project);
        }

        /// <summary>History begins in the Agrarian age: the check is a farming town's.</summary>
        private static void FarmingTown()
        {
            foreach (ResearchProjectDef p in DefDatabase<EraDef>.GetNamed("SticksAndStones").Projects) SeedForSetup(p);
            Assert.False(TownIntake.ForagersShare(), "the town is past the first age");
        }

        /// <summary>A day's reading of a town eating 10 a day with <paramref name="days"/> of food put by.</summary>
        private static FoodForecast.Reading Held(float days) =>
            new FoodForecast.Reading(10f * days, 10f, 0f, float.PositiveInfinity, hasTrend: true, stockThen: 10f * days);

        private static void Days(FoodWatch.Entry entry, float daysPutBy, int days)
        {
            for (int i = 0; i < days; i++) PreventiveCheck.Note(entry, Held(daysPutBy));
        }

        [Fact]
        public void The_factor_is_gentle_never_zero_and_exactly_one_with_the_larder_in_hand()
        {
            Assert.Equal(1f, PreventiveCheck.Factor(1f));
            float bare = PreventiveCheck.Factor(0f);
            Assert.InRange(bare, 0.5f, 0.95f);
            Assert.Equal(PreventiveCheck.BareStoresBirthFactor, bare, 5);
            float half = PreventiveCheck.Factor(0.5f);
            Assert.True(bare < half && half < 1f);
            Assert.Equal(1f, PreventiveCheck.StoresShare(TownIntake.WelcomeDays));
            Assert.Equal(1f, PreventiveCheck.StoresShare(float.PositiveInfinity));
            Assert.Equal(0f, PreventiveCheck.StoresShare(0f));
        }

        [Fact]
        public void A_farming_town_with_nothing_put_by_for_a_season_reads_well_under_full_and_one_bad_day_barely_moves_it()
        {
            FarmingTown();
            var oneDay = new FoodWatch.Entry { tile = 1 };
            Days(oneDay, 0f, 1);
            Assert.InRange(oneDay.putByShare, 0.9f, 0.999f);

            var season = new FoodWatch.Entry { tile = 2 };
            Days(season, 0f, GenDate.DaysPerQuadrum);
            Assert.InRange(season.putByShare, 0.25f, 0.5f); // about 1/e left after one season's memory
            Assert.True(PreventiveCheck.Factor(season.putByShare) < 0.9f);

            // Hand to mouth for a year: the full check, never more.
            Days(season, 0f, GenDate.DaysPerYear);
            Assert.InRange(PreventiveCheck.Factor(season.putByShare), PreventiveCheck.BareStoresBirthFactor, PreventiveCheck.BareStoresBirthFactor + 0.02f);

            // A harvest put by, and the barns stay full: the share comes back.
            Days(season, 2f * TownIntake.WelcomeDays, 3 * GenDate.DaysPerQuadrum);
            Assert.True(season.putByShare > 0.9f);
        }

        [Fact]
        public void A_town_that_holds_its_larder_every_day_reads_exactly_one()
        {
            FarmingTown();
            var entry = new FoodWatch.Entry { tile = 3 };
            Days(entry, TownIntake.WelcomeDays, GenDate.DaysPerYear);
            Days(entry, 40f, GenDate.DaysPerYear);
            Assert.Equal(1f, entry.putByShare);
            Assert.Equal(1f, PreventiveCheck.Factor(entry.putByShare));
        }

        [Fact]
        public void A_foraging_band_is_untouched_and_its_first_farming_season_starts_clean()
        {
            Assert.True(TownIntake.ForagersShare(), "a new game is a foraging band");
            var entry = new FoodWatch.Entry { tile = 4 };
            Days(entry, 0f, GenDate.DaysPerYear);
            Assert.Equal(1f, entry.putByShare);
            FarmingTown();
            Days(entry, 0f, 1);
            Assert.InRange(entry.putByShare, 0.9f, 0.999f);
        }

        [Fact]
        public void The_birth_factor_reads_the_towns_own_season_and_nothing_for_a_town_nobody_watches()
        {
            var town = new Settlement(WorldObjectDefOf.Settlement, 7, null, "Hearth", 0);
            var other = new Settlement(WorldObjectDefOf.Settlement, 8, null, "Elsewhere", 0);
            FoodWatch.Entry entry = FoodWatch.Current.For(town.tile);
            entry.putByShare = 0f;

            // The first age: no check, however bare the barns.
            Assert.Equal(1f, PreventiveCheck.BirthFactor(town));

            FarmingTown();
            Assert.Equal(PreventiveCheck.BareStoresBirthFactor, PreventiveCheck.BirthFactor(town), 5);
            Assert.Equal(1f, PreventiveCheck.BirthFactor(other));
            Assert.Equal(1f, PreventiveCheck.BirthFactor(null));
        }

        private static List<Pawn> Couples(int n)
        {
            var population = new List<Pawn>();
            for (int i = 0; i < n; i++)
            {
                Pawn a = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, fixedGender: Gender.Male, fixedBiologicalAge: 25f));
                Pawn b = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, fixedGender: Gender.Female, fixedBiologicalAge: 25f));
                Find.FamilyManager.FoundHousehold(a, b, 0);
                population.Add(a);
                population.Add(b);
            }
            Find.TickManager.DebugSetTicksGame(DemographyTuning.MinBirthIntervalTicks * 2);
            return population;
        }

        [Fact]
        public void The_birth_roll_takes_the_factor_and_a_factor_of_one_is_the_roll_it_always_was()
        {
            List<Pawn> fed = Couples(12);
            int before = fed.Count;
            Find.FamilyManager.ProcessBirths(fed, 1f);
            Assert.True(fed.Count > before, "twelve fed couples and not one child");

            Find.FamilyManager = new FamilyManager();
            List<Pawn> none = Couples(12);
            int noneBefore = none.Count;
            Find.FamilyManager.ProcessBirths(none, 0f);
            Assert.Equal(noneBefore, none.Count);
        }

        [Fact]
        public void The_season_of_stores_survives_a_save_and_load()
        {
            var entry = new FoodWatch.Entry { tile = 9, putByShare = 0.42f };
            string xml = Scribe.SaveToString(entry, "entry");
            FoodWatch.Entry loaded = Scribe.Load<FoodWatch.Entry>(xml, "entry", out IReadOnlyList<string> errors);
            Assert.Empty(errors);
            Assert.Equal(0.42f, loaded.putByShare, 4);

            // A save from before the field reads as a full larder.
            string old = xml.Replace("<putByShare>0.42</putByShare>", "");
            Assert.DoesNotContain("putByShare", old);
            FoodWatch.Entry fromOld = Scribe.Load<FoodWatch.Entry>(old, "entry", out _);
            Assert.Equal(1f, fromOld.putByShare);
        }
    }
}
