using System.Collections.Generic;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Factions;
using SimWorld.Letters;
using SimWorld.Pawns;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.World;

using Xunit;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// Backlog 118: eclipses came in clusters, 7 foretold in 60 days (hands-off 99), 3 in 18 (militarist 101), two
    /// over one town 13 days apart. A total eclipse over one place is a once-in-generations sight (about once in
    /// 375 years on average). These pin the gap and the rarity, not the content's numbers: a town that has seen
    /// one does not see another for years, and over a long run eclipses stay a handful.
    /// </summary>
    [Collection("GlobalDefs")]
    public class EclipseFrequencyTests : ContentTestBase
    {
        public EclipseFrequencyTests(CoreContentFixture content) : base(content)
        {
            Find.Storyteller = new global::SimWorld.Director.Storyteller();
            Find.FactionManager = new FactionManager();
            Find.LetterStack = new LetterStack();
            Find.God = new global::SimWorld.God.GodManager();
            Find.ResearchManager = new ResearchManager();
            NameUseChecker.Clear();
        }

        private static IncidentDef Eclipse => DefDatabase<IncidentDef>.GetNamed("Eclipse");

        private CivilizationTarget Civ()
        {
            var settlement = new Settlement(WorldObjectDefOf.Settlement, 0, null, "Hearth", 0);
            for (int i = 0; i < 4; i++) settlement.AddCitizen(NewHuman("Watcher" + i));
            var civ = new CivilizationTarget(Find.Storyteller);
            civ.SetSettlements(new[] { settlement });
            return civ;
        }

        [Fact]
        public void A_town_that_has_seen_an_eclipse_does_not_see_another_for_years()
        {
            CivilizationTarget civ = Civ();
            int first = (Eclipse.earliestDay + 1) * GenDate.TicksPerDay;
            Find.TickManager.DebugSetTicksGame(first);
            Assert.True(Eclipse.Worker.CanFireNow(new IncidentParms { target = civ }));
            Assert.True(Eclipse.Worker.TryExecute(new IncidentParms { target = civ }));

            // Years, not days: the Dec 13 runs had two over one town 13 days apart.
            Assert.True(Eclipse.minRefireDays >= 4 * GenDate.DaysPerYear,
                "an eclipse may come back within " + Eclipse.minRefireDays + " days");
            foreach (int days in new[] { 13, GenDate.DaysPerYear, (int)Eclipse.minRefireDays - 1 })
            {
                Find.TickManager.DebugSetTicksGame(first + days * GenDate.TicksPerDay);
                Assert.False(Eclipse.Worker.CanFireNow(new IncidentParms { target = civ }), "another eclipse " + days + " days later");
            }
            Find.TickManager.DebugSetTicksGame(first + (int)(Eclipse.minRefireDays * GenDate.TicksPerDay));
            Assert.True(Eclipse.Worker.CanFireNow(new IncidentParms { target = civ }));
        }

        /// <summary>The most a long run can see, even if the narrator picked an eclipse every time it was allowed
        /// to: fifteen game years, the length of the soak runs, hold a handful at most, every gap years long.</summary>
        [Fact]
        public void Over_fifteen_years_eclipses_stay_a_handful_however_often_the_narrator_reaches_for_one()
        {
            CivilizationTarget civ = Civ();
            var days = new List<int>();
            for (int day = 0; day <= 15 * GenDate.DaysPerYear; day++)
            {
                Find.TickManager.DebugSetTicksGame(day * GenDate.TicksPerDay);
                if (!Eclipse.Worker.CanFireNow(new IncidentParms { target = civ })) continue;
                Assert.True(Eclipse.Worker.TryExecute(new IncidentParms { target = civ }));
                days.Add(day);
            }

            Assert.InRange(days.Count, 1, 4);
            for (int i = 1; i < days.Count; i++) Assert.True(days[i] - days[i - 1] >= 4 * GenDate.DaysPerYear, "eclipses on days " + days[i - 1] + " and " + days[i]);
        }

        [Fact]
        public void An_eclipse_is_rarer_than_an_ordinary_misc_event()
        {
            float total = 0f;
            int count = 0;
            foreach (IncidentDef def in DefDatabase<IncidentDef>.AllDefsListForReading)
            {
                if (def.category?.defName != "Misc") continue;
                total += def.baseChance;
                count++;
            }
            Assert.True(count > 3);
            Assert.True(Eclipse.baseChance <= total / count / 2f,
                "an eclipse should be picked well under half as often as an ordinary misc event");
        }
    }
}
