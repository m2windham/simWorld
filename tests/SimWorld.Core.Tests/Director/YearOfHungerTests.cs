
using SimWorld.Director;
using SimWorld.Letters;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using Xunit;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// A year of hunger is remembered as one, and "a quiet year" means nothing happened (backlog 126). Hands-off seed 99
    /// closed year 10 as "a quiet year" with the stores at nothing and thirty of forty-five starving.
    /// </summary>
    [Collection("GlobalDefs")]
    public class YearOfHungerTests : ContentTestBase
    {
        public YearOfHungerTests(CoreContentFixture content) : base(content)
        {
            Find.Storyteller = new Storyteller();
            Find.LetterStack = new LetterStack();
        }

        private static readonly ChronicleEntry[] None = new ChronicleEntry[0];

        [Fact]
        public void A_year_people_starved_in_is_named_for_it_ahead_of_its_ordinary_firsts()
        {
            var firstRaid = new ChronicleEntry(10, "RaidEnemy", "the civilization", 100f) { isMoment = true };
            var death = new ChronicleEntry(40, "Death", "Corrin (lived long)", 0f) { isMoment = true, deathCause = DeathCause.Age };

            Assert.Equal("the year 7 starved", YearReckoning.NameOfYear(new[] { firstRaid, death }, 0, 100, 9, 1, starved: 7, mostHungry: 30, people: 45, foodDaysAtEnd: 0f));
            Assert.Equal("the hungry year", YearReckoning.NameOfYear(new[] { firstRaid, death }, 0, 100, 1, 1, starved: 0, mostHungry: 30, people: 45, foodDaysAtEnd: 0f));
        }

        [Fact]
        public void A_day_of_many_deaths_still_names_the_year_before_its_hunger()
        {
            var worst = new ChronicleEntry(30, "Worst day: 6 people died in a single day.", "", 6f) { isMoment = true };
            Assert.Equal("the year 6 died in one day", YearReckoning.NameOfYear(new[] { worst }, 0, 100, 8, 0, starved: 2, mostHungry: 10, people: 40));
        }

        [Fact]
        public void A_year_is_quiet_only_with_no_raid_no_death_nobody_hungry_and_food_in_store()
        {
            Assert.Equal("a quiet year", YearReckoning.NameOfYear(None, 0, 100, 0, 0, 0, 0, 40, 30f));
            Assert.NotEqual("a quiet year", YearReckoning.NameOfYear(None, 0, 100, 0, 0, 0, mostHungry: 1, people: 40, foodDaysAtEnd: 30f));
            Assert.NotEqual("a quiet year", YearReckoning.NameOfYear(None, 0, 100, 0, raids: 1, 0, 0, 40, 30f));
            Assert.NotEqual("a quiet year", YearReckoning.NameOfYear(None, 0, 100, deaths: 1, 0, 0, 0, 40, 30f));
            Assert.Equal("a lean year", YearReckoning.NameOfYear(None, 0, 100, 0, 0, 0, 0, 40, foodDaysAtEnd: 0.2f));
        }

        [Fact]
        public void One_hungry_mouth_in_a_big_town_does_not_outrank_a_named_death_but_a_famine_does()
        {
            var death = new ChronicleEntry(40, "Death", "Corrin (lived long)", 0f) { isMoment = true, deathCause = DeathCause.Age };
            Assert.Equal("the year Corrin died", YearReckoning.NameOfYear(new[] { death }, 0, 100, 1, 0, 0, mostHungry: 1, people: 40));
            Assert.False(YearReckoning.HungryYear(1, 40));
            Assert.True(YearReckoning.HungryYear(20, 40));
        }

        [Fact]
        public void The_reckoning_letter_says_how_many_went_hungry_and_how_many_starved()
        {
            YearReckoning year = Find.Storyteller.yearReckoning;
            year.Begin(0);
            year.NoteHunger(4);
            year.NoteHunger(12);
            year.NoteHunger(6);
            for (int i = 0; i < 3; i++)
            {
                Find.Storyteller.deaths.Record(DeathCause.Starvation);
                Find.Storyteller.deaths.RecordDiedOf("Malnutrition");
            }
            year.AddSeason(new SeasonTally(0, 3, 0, 0), false, GenDate.TicksPerQuadrum);
            year.AddSeason(new SeasonTally(0, 0, 0, 0), true, GenDate.TicksPerYear);

            Letter letter = Assert.Single(Find.LetterStack.LettersListForReading, l => l.def == CalendarLetterDefOf.YearReckoning);
            Assert.Contains("the year 3 starved", letter.label, System.StringComparison.Ordinal);
            Assert.DoesNotContain("quiet", letter.label, System.StringComparison.Ordinal);
            Assert.Contains("at the worst 12 of our people went hungry, and 3 starved to death.", letter.text, System.StringComparison.Ordinal);
        }

        [Fact]
        public void The_year_s_hunger_survives_a_save()
        {
            YearReckoning year = Find.Storyteller.yearReckoning;
            year.Begin(0);
            year.NoteHunger(17);
            YearReckoning loaded = Scribe.Load<YearReckoning>(Scribe.SaveToString(year, "y"), "y");
            // The worst count is carried: a lower day after the load does not replace it.
            loaded.NoteHunger(2);
            string saved = Scribe.SaveToString(loaded, "y");
            Assert.Contains("<mostHungry>17</mostHungry>", saved, System.StringComparison.Ordinal);
        }
    }
}
