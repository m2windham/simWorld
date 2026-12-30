using System;
using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.God.View;
using SimWorld.Letters;
using SimWorld.Pawns;
using SimWorld.Research;
using SimWorld.Scenario;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.World;

using Xunit;

namespace SimWorld.Tests.Research
{
    /// <summary>
    /// Backlog 132: two asks of an age met on one day. Handsoff-99 day 127 read "A smithy stands: the Bronze age's ask is
    /// met. Every other ask of the Bronze age is met; 10 of its research projects remain." and then the same of the
    /// bronze, so the first line claimed every other ask met before the second had been told, and the trailer came twice.
    /// Now each says it met one of the age's asks, and what the age still asks is said once, after the last.
    /// </summary>
    [Collection("GlobalDefs")]
    public class MilestoneSameDayTests : ContentTestBase
    {
        public MilestoneSameDayTests(CoreContentFixture content) : base(content)
        {
            NameUseChecker.Clear();
        }

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static int Day => GenDate.TicksPerDay;

        private static EraCondition_Made Made(string thing, int count) =>
            new EraCondition_Made { things = new List<ThingDef> { Def(thing) }, count = count, verb = "made" };

        private sealed class FirstEraAsking : IDisposable
        {
            private readonly EraDef first;
            private readonly List<EraCondition> shipped;

            public FirstEraAsking(params EraCondition[] conditions)
            {
                Game game = Game.NewGame(ScenarioDefOf.TribalStart.scenario, "era-goals", subdivisionOverride: 3, soloStart: true,
                    startTile: WrittenOnSite.Of("era-goals"), bandSize: 20);
                Settlement settlement = game.World!.worldObjects.OfType<Settlement>().First();
                Assert.Equal(GodCommandOutcome.Done, GodCommands.OpenSettlement(settlement.tile).Outcome);
                first = DefDatabase<EraDef>.GetNamed("SticksAndStones");
                shipped = first.conditions;
                first.conditions = conditions.ToList();
                foreach (ResearchProjectDef p in first.Projects) Find.ResearchManager.FinishProject(p);
            }

            public void Dispose() => first.conditions = shipped;
        }

        private static int Count(string text, string part)
        {
            int n = 0;
            for (int i = text.IndexOf(part, StringComparison.Ordinal); i >= 0; i = text.IndexOf(part, i + part.Length, StringComparison.Ordinal)) n++;
            return n;
        }

        [Fact]
        public void Two_asks_met_on_one_day_each_say_one_of_its_asks_and_what_is_still_asked_comes_once_at_the_end()
        {
            using var era = new FirstEraAsking(Made("Steel", 10), Made("Iron", 10), Made("Gold", 10));
            EraGoalWatch watch = Find.God.EraGoals;
            watch.Check(0);

            Find.ResearchManager.Industry.Notify_Made(Def("Steel"), 10);
            Find.ResearchManager.Industry.Notify_Made(Def("Iron"), 10);
            watch.Check(Day);

            Letter letter = Assert.Single(Find.LetterStack.LettersListForReading, l => l.def == EraGoalLetterDefOf.EraMilestone);
            Assert.Equal(2, Count(letter.text, "one of the "));
            Assert.Equal(0, Count(letter.text, "'s ask is met."));
            Assert.Equal(1, Count(letter.text, "Still asked:"));
            Assert.EndsWith("\"" + DefDatabase<EraDef>.GetNamed("SticksAndStones").conditions[2].Label + "\".", letter.text, StringComparison.Ordinal);

            List<string> lines = Find.Storyteller.Chronicle.Select(e => e.incidentDefName).Where(t => t.StartsWith("Milestone:", StringComparison.Ordinal)).ToList();
            Assert.Equal(2, lines.Count);
            Assert.Equal(1, lines.Count(l => l.Contains("Still asked:", StringComparison.Ordinal)));
        }

        [Fact]
        public void The_last_two_asks_met_together_say_once_that_every_ask_is_met()
        {
            using var era = new FirstEraAsking(Made("Steel", 10), Made("Iron", 10));
            EraGoalWatch watch = Find.God.EraGoals;
            watch.Check(0);

            Find.ResearchManager.Industry.Notify_Made(Def("Steel"), 10);
            Find.ResearchManager.Industry.Notify_Made(Def("Iron"), 10);
            watch.Check(Day);

            List<Letter> letters = Find.LetterStack.LettersListForReading.Where(l => l.def == EraGoalLetterDefOf.EraMilestone).ToList();
            string all = string.Join("\n", letters.Select(l => l.text));
            Assert.Equal(1, Count(all, "Every ask of the "));
            Assert.DoesNotContain("Every other ask", all, StringComparison.Ordinal);
        }
    }
}
