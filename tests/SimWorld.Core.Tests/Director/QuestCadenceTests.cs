using System.Linq;
using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using Xunit;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// Requests from neighbours come on a clock of their own, not only from the random draw. Before the cycle, a
    /// peaceful town could go ten years with three offers (seed 99 played as a trader saw two choices in 600 days).
    /// The cycle's numbers are unsourced, so these tests pin a band rather than the values.
    /// </summary>
    public class QuestCadenceTests : ContentTestBase
    {
        public QuestCadenceTests(CoreContentFixture content) : base(content)
        {
        }

        private static StorytellerCompProperties_OnOffCycle QuestCycle(string teller) =>
            DefDatabase<StorytellerDef>.GetNamed(teller).comps!
                .OfType<StorytellerCompProperties_OnOffCycle>()
                .Single(c => c.category != null && c.category.defName == "GiveQuest");

        /// <summary>How many offers the cycle asks for over <paramref name="days"/>, averaged over twenty seeds.</summary>
        private static double MeanRolls(StorytellerCompProperties_OnOffCycle p, int days)
        {
            int interval = global::SimWorld.Director.Storyteller.IncidentCycleLengthTicks;
            long total = 0;
            const int seeds = 20;
            for (int seed = 1; seed <= seeds; seed++)
            {
                var random = new RandomStream(seed);
                var target = new CivilizationTarget();
                for (int t = 0; t < days * GenDate.TicksPerDay; t += interval)
                {
                    Find.TickManager.DebugSetTicksGame(t);
                    total += IncidentCycleUtility.IncidentCountThisInterval(target, random, p.minDaysPassed, p.onDays,
                        p.offDays, p.minSpacingDays, p.numIncidentsRange.min, p.numIncidentsRange.max,
                        p.acceptFractionByDaysPassedCurve);
                }
            }
            return total / (double)seeds;
        }

        [Theory]
        [InlineData("Cassandra_Classic")]
        [InlineData("Phoebe_Chillax")]
        public void A_town_is_asked_something_every_few_weeks_not_every_few_years(string teller)
        {
            // Ten years. Between one offer a month and one a week: often enough that a peaceful town has choices
            // to make, rarely enough that the same few kinds of request do not become a chore.
            double rolls = MeanRolls(QuestCycle(teller), 600);
            Assert.InRange(rolls, 20.0, 80.0);
        }

        [Fact]
        public void The_gentler_teller_asks_no_more_often_than_the_annalist()
        {
            Assert.True(MeanRolls(QuestCycle("Phoebe_Chillax"), 600) <= MeanRolls(QuestCycle("Cassandra_Classic"), 600));
        }

        [Fact]
        public void No_request_comes_before_the_town_has_settled()
        {
            Assert.True(QuestCycle("Cassandra_Classic").minDaysPassed >= 3f);
            Assert.True(QuestCycle("Phoebe_Chillax").minDaysPassed >= 3f);
        }

        [Fact]
        public void A_lost_caravan_is_not_most_of_the_offers()
        {
            // With an offer cycle every two to three weeks, the search party's own spacing has to be longer than a
            // cycle or it becomes nearly every offer (round 4 fix check, trader 99: five of seven offers in 108 days).
            SimWorld.Quests.QuestScriptDef search = DefDatabase<SimWorld.Quests.QuestScriptDef>.GetNamed("Quest_SearchParty");
            Assert.InRange(search.minRefireDays, 20f, 60f);
            Assert.True(search.declinedRefireDays >= search.minRefireDays, "a refusal keeps it away at least as long");
        }
    }
}
