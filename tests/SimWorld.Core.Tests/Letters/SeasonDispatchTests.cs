using System.Linq;
using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Letters;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using Xunit;

namespace SimWorld.Tests.Letters
{
    /// <summary>
    /// The season's dispatch (lane L1, Boredom C1/C2) and the year's reckoning, the winter count (Boredom C7,
    /// Pacing P3b): routine news collects into one letter at each season's turn, and the year is named after
    /// what it will be remembered for.
    /// </summary>
    [Collection("GlobalDefs")]
    public class SeasonDispatchTests : ContentTestBase
    {
        public SeasonDispatchTests(CoreContentFixture content) : base(content)
        {
            Find.LetterStack = new LetterStack();
        }

        private static Storyteller Teller => Find.Storyteller;

        private static Letter[] Of(SimWorld.Letters.LetterDef def) =>
            Find.LetterStack.LettersListForReading.Where(l => l.def == def).ToArray();

        /// <summary>Moves the clock just past the next quadrum boundary and ticks the dispatch.</summary>
        private static void NextSeason()
        {
            int quadrum = SeasonDispatch.QuadrumIndex(Find.TickManager.TicksAbs, 0f);
            int boundary = (quadrum + 1) * GenDate.TicksPerQuadrum - Find.TickManager.GameStartAbsTick;
            Find.TickManager.DebugSetTicksGame(boundary + 1);
            Teller.seasonDispatch.SeasonTick(null);
        }

        // ---- the dispatch ----

        [Fact]
        public void A_season_with_news_sends_one_dispatch_with_its_tally_and_discoveries()
        {
            Teller.seasonDispatch.SeasonTick(null);
            Teller.seasonDispatch.NoteDiscovery("Cordage");
            Teller.seasonDispatch.NoteDiscovery("Counting");
            Teller.seasonDispatch.NoteWeather("a heat wave of 3 days");
            Teller.RecordChronicle("Birth: Ada joins family 1.");
            Teller.RecordChronicle("Wanderer: Hollowell joins Bramblemarsh.");

            NextSeason();

            Letter dispatch = Assert.Single(Of(CalendarLetterDefOf.SeasonDispatch));
            Assert.Contains("dispatch, year 1", dispatch.label);
            Assert.StartsWith("1 born and 1 newcomer settled.", dispatch.text);
            Assert.Contains("Cordage and Counting", dispatch.text);
            Assert.Contains("a heat wave of 3 days", dispatch.text);
            Assert.Empty(Teller.seasonDispatch.Discoveries);
            Assert.Empty(Teller.seasonDispatch.Weather);
        }

        [Fact]
        public void A_season_with_nothing_to_tell_sends_nothing()
        {
            Teller.seasonDispatch.SeasonTick(null);
            NextSeason();
            Assert.Empty(Of(CalendarLetterDefOf.SeasonDispatch));
        }

        [Fact]
        public void Within_a_season_nothing_is_sent()
        {
            Teller.seasonDispatch.SeasonTick(null);
            Teller.seasonDispatch.NoteDiscovery("Cordage");
            Find.TickManager.DebugSetTicksGame(GenDate.TicksPerDay);
            Teller.seasonDispatch.SeasonTick(null);
            Assert.Empty(Of(CalendarLetterDefOf.SeasonDispatch));
        }

        [Fact]
        public void A_fired_raid_is_counted_and_a_free_form_line_is_not()
        {
            Assert.True(SeasonDispatch.IsRaid("RaidEnemy"));
            Assert.False(SeasonDispatch.IsRaid("TraderCaravanArrival"));
            Assert.False(SeasonDispatch.IsRaid("Raid: the Bone Horde came."));
        }

        [Fact]
        public void A_long_list_is_cut_with_a_count_of_the_rest()
        {
            string list = SeasonDispatch.ListOf(new[] { "a", "b", "c", "d", "e", "f" }, 4);
            Assert.Equal("a, b, c, d and 2 more", list);
            Assert.Equal("a and b", SeasonDispatch.ListOf(new[] { "a", "b" }, 4));
        }

        [Fact]
        public void A_southern_seat_names_the_season_half_a_year_on()
        {
            Assert.Equal(Season.Spring, SeasonDispatch.SeasonOf(0, 40f));
            Assert.Equal(Season.Fall, SeasonDispatch.SeasonOf(0, -40f));
            Assert.Equal(Season.Winter, SeasonDispatch.SeasonOf(3, 40f));
        }

        [Fact]
        public void The_dispatch_survives_a_save_part_way_through_a_season()
        {
            var dispatch = new SeasonDispatch();
            dispatch.SeasonTick(null);
            dispatch.NoteDiscovery("Cordage");
            dispatch.NoteWeather("a cold snap of 2 days");

            SeasonDispatch loaded = Scribe.Load<SeasonDispatch>(Scribe.SaveToString(dispatch, "dispatch"), "dispatch");
            Assert.Equal(new[] { "Cordage" }, loaded.Discoveries);
            Assert.Equal(new[] { "a cold snap of 2 days" }, loaded.Weather);

            // It resumes its season rather than starting over: the boundary still sends.
            Teller.seasonDispatch = loaded;
            NextSeason();
            Assert.Single(Of(CalendarLetterDefOf.SeasonDispatch));
        }

        // ---- the year ----

        [Fact]
        public void A_full_year_closes_with_a_reckoning_and_its_tally()
        {
            YearReckoning year = Teller.yearReckoning;
            year.Begin(0);
            year.NoteDiscovery("Pottery", true);
            year.NoteDiscovery("Cordage", false);
            year.AddSeason(new SeasonTally(2, 1, 1, 3), false, GenDate.TicksPerQuadrum);
            Assert.Empty(Of(CalendarLetterDefOf.YearReckoning));

            year.AddSeason(new SeasonTally(1, 0, 0, 0), true, GenDate.TicksPerYear);

            Letter letter = Assert.Single(Of(CalendarLetterDefOf.YearReckoning));
            Assert.StartsWith("Year 1: ", letter.label);
            Assert.Contains("3 born, 1 died and 1 newcomer settled", letter.text);
            Assert.Contains("3 raids came", letter.text);
            Assert.Contains("learned 2 things, among them Pottery", letter.text);
            Assert.Equal(2, year.YearNumber);
        }

        [Fact]
        public void A_first_year_shorter_than_half_a_year_is_carried_into_the_next()
        {
            YearReckoning year = Teller.yearReckoning;
            year.Begin(0);
            year.AddSeason(new SeasonTally(1, 0, 0, 0), true, GenDate.TicksPerDay);
            Assert.Empty(Of(CalendarLetterDefOf.YearReckoning));
            Assert.Equal(1, year.YearNumber);

            year.AddSeason(new SeasonTally(1, 0, 0, 0), true, GenDate.TicksPerYear);
            Letter letter = Assert.Single(Of(CalendarLetterDefOf.YearReckoning));
            Assert.Contains("2 born", letter.text);
        }

        [Fact]
        public void A_first_year_of_two_full_seasons_closes_at_its_first_winter()
        {
            YearReckoning year = Teller.yearReckoning;
            year.Begin(GenDate.TicksPerHour);
            year.AddSeason(new SeasonTally(1, 0, 0, 0), false, GenDate.TicksPerQuadrum);
            year.AddSeason(new SeasonTally(1, 0, 0, 0), true, 2 * GenDate.TicksPerQuadrum);
            Assert.Single(Of(CalendarLetterDefOf.YearReckoning));
            Assert.Equal(2, year.YearNumber);
        }

        [Fact]
        public void The_year_is_named_after_what_would_be_remembered_first()
        {
            var firstRaid = new ChronicleEntry(10, "RaidEnemy", "the civilization", 100f) { isMoment = true };
            var era = new ChronicleEntry(20, "Era reached: Bronze age, after Agrarian.", "", 0f) { isMoment = true };
            var worst = new ChronicleEntry(30, "Worst day: 4 people died in a single day.", "", 4f) { isMoment = true };
            var death = new ChronicleEntry(40, "Death", "Corrin (lived long)", 0f) { isMoment = true, deathCause = DeathCause.Age };

            Assert.Equal("the year 4 died in one day", YearReckoning.NameOfYear(new[] { firstRaid, era, worst, death }, 0, 100, 0, 0));
            Assert.Equal("the year the Bronze age began", YearReckoning.NameOfYear(new[] { firstRaid, era, death }, 0, 100, 0, 0));
            Assert.Equal("the year Corrin died", YearReckoning.NameOfYear(new[] { firstRaid, death }, 0, 100, 0, 0));
            Assert.Equal("the year of the first raid", YearReckoning.NameOfYear(new[] { firstRaid }, 0, 100, 0, 0));
        }

        [Fact]
        public void Moments_outside_the_year_do_not_name_it_and_a_year_without_one_is_named_by_its_tally()
        {
            var old = new ChronicleEntry(5, "Worst day: 9 people died in a single day.", "", 9f) { isMoment = true };
            Assert.Equal("the year we lost 3", YearReckoning.NameOfYear(new[] { old }, 10, 100, 3, 0));
            Assert.Equal("the year of 4 raids", YearReckoning.NameOfYear(new ChronicleEntry[0], 10, 100, 0, 4));
            // A raid and a burial is not a quiet year (backlog 126): quiet is nothing at all.
            Assert.Equal("the year raiders came", YearReckoning.NameOfYear(new ChronicleEntry[0], 10, 100, 1, 1));
            Assert.Equal("the year we lost one", YearReckoning.NameOfYear(new ChronicleEntry[0], 10, 100, 1, 0));
            Assert.Equal("a quiet year", YearReckoning.NameOfYear(new ChronicleEntry[0], 10, 100, 0, 0));
        }

        [Fact]
        public void An_age_already_called_an_age_is_not_called_one_twice()
        {
            Assert.Equal("Bronze age", YearReckoning.AgeName("Bronze age"));
            Assert.Equal("Agrarian age", YearReckoning.AgeName("Agrarian"));
        }

        [Fact]
        public void The_year_survives_a_save_part_way_through()
        {
            var year = new YearReckoning();
            year.Begin(0);
            year.NoteDiscovery("Pottery", true);
            year.AddSeason(new SeasonTally(2, 0, 0, 1), false, GenDate.TicksPerQuadrum);

            YearReckoning loaded = Scribe.Load<YearReckoning>(Scribe.SaveToString(year, "year"), "year");
            loaded.AddSeason(new SeasonTally(0, 0, 0, 0), true, GenDate.TicksPerYear);

            Letter letter = Assert.Single(Of(CalendarLetterDefOf.YearReckoning));
            Assert.Contains("2 born", letter.text);
            Assert.Contains("1 raid came", letter.text);
            Assert.Contains("Pottery", letter.text);
        }

        [Fact]
        public void The_storyteller_saves_its_dispatch_and_its_year()
        {
            Teller.def = DefDatabase<StorytellerDef>.GetNamed("Cassandra_Classic");
            Teller.difficulty = DefDatabase<DifficultyDef>.GetNamed("Medium");
            Teller.seasonDispatch.SeasonTick(null);
            Teller.seasonDispatch.NoteDiscovery("Cordage");
            Teller.yearReckoning.NoteDiscovery("Cordage", false);

            Storyteller loaded = Scribe.Load<Storyteller>(
                Scribe.SaveToString(Teller, "storyteller"), "storyteller", out System.Collections.Generic.IReadOnlyList<string> errors);
            Assert.Empty(errors);
            Assert.Equal(new[] { "Cordage" }, loaded.seasonDispatch.Discoveries);
            Assert.Equal(1, loaded.yearReckoning.YearNumber);
        }
    }
}
