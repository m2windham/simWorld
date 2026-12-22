using System.Linq;

using SimWorld.Defs;
using SimWorld.God.View;
using SimWorld.Pawns;
using SimWorld.Scenario;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Thoughts;
using SimWorld.World;

using Xunit;

namespace SimWorld.Tests.God
{
    /// <summary>
    /// The roster row carries the heaviest thought on a person's mind (<see cref="CitizenLine.WorstThoughtLabel"/>,
    /// <see cref="CitizenLine.WorstThoughtOffset"/>), so "who is unhappy, and why?" is one glance down the People
    /// list rather than a click per person. It must be the same reading the citizen sheet puts at the top of
    /// <see cref="CitizenView.Thoughts"/>, never a second calculation that drifts from it.
    /// </summary>
    [Collection("GlobalDefs")]
    public class CitizenLineWorstThoughtTests : ContentTestBase
    {
        public CitizenLineWorstThoughtTests(CoreContentFixture content) : base(content)
        {
            NameUseChecker.Clear();
        }

        private static Settlement Opened(string seed)
        {
            Game game = Game.NewGame(ScenarioDefOf.TribalStart.scenario, seed, subdivisionOverride: 3, soloStart: true, bandSize: 20);
            Settlement settlement = game.CivilizationTarget.Seat!;
            Assert.Equal(GodCommandOutcome.Done, GodCommands.OpenSettlement(settlement.tile).Outcome);
            return settlement;
        }

        private static CitizenLine LineOf(Settlement settlement, Pawn pawn) =>
            GodViewSnapshot.CitizensOf(settlement.tile)!.Citizens.Single(c => c.ThingId == pawn.thingIDNumber);

        private static void ClearMemories(ThoughtHandler thoughts)
        {
            foreach (Thought_Memory m in thoughts.memories.Memories.ToList()) thoughts.memories.RemoveMemory(m);
        }

        [Fact]
        public void A_citizen_given_a_grievance_shows_it_as_the_worst_thought_on_their_row()
        {
            Settlement settlement = Opened("roster-worst-thought");
            Pawn pawn = settlement.Citizens.First(p => p.Spawned && p.needs?.mood != null);
            ThoughtHandler thoughts = pawn.needs.mood!.thoughts;
            ClearMemories(thoughts);
            ThoughtDef insulted = DefDatabase<ThoughtDef>.GetNamed("Insulted");
            for (int i = 0; i < 3; i++) thoughts.memories.TryGainMemory(insulted);
            thoughts.memories.TryGainMemory(DefDatabase<ThoughtDef>.GetNamed("Catharsis"));

            CitizenLine line = LineOf(settlement, pawn);
            CitizenView sheet = GodViewSnapshot.Citizen(pawn.thingIDNumber)!;
            ThoughtLine insultedRow = Assert.Single(sheet.Thoughts, t => t.DefName == "Insulted");

            Assert.NotNull(line.WorstThoughtLabel);
            Assert.True(line.WorstThoughtOffset < 0f, "The worst thought is a burden: its offset is negative.");
            Assert.True(line.WorstThoughtOffset <= insultedRow.MoodOffset, "Nothing on the sheet weighs more than the row's worst.");
            // The sheet's top row, label and cost alike: the same reading, not a second formula.
            Assert.Equal(sheet.Thoughts[0].Label, line.WorstThoughtLabel);
            Assert.Equal(sheet.Thoughts[0].MoodOffset, line.WorstThoughtOffset, 3);
            Assert.Equal(insultedRow.Label, line.WorstThoughtLabel);
            // Shown in words, never the defName, and never the good thought.
            Assert.NotEqual("Insulted", line.WorstThoughtLabel);
            Assert.NotEqual(sheet.Thoughts.Single(t => t.DefName == "Catharsis").Label, line.WorstThoughtLabel);
        }

        [Fact]
        public void Only_good_thoughts_leave_the_worst_thought_empty_and_a_grievance_fills_it()
        {
            Settlement settlement = Opened("roster-worst-thought-none");
            Pawn pawn = settlement.Citizens.First(p => p.Spawned && p.needs?.mood != null);
            ThoughtHandler thoughts = pawn.needs.mood!.thoughts;
            ClearMemories(thoughts);
            thoughts.memories.TryGainMemory(DefDatabase<ThoughtDef>.GetNamed("Catharsis"));

            CitizenView sheet = GodViewSnapshot.Citizen(pawn.thingIDNumber)!;
            CitizenLine line = LineOf(settlement, pawn);
            Assert.All(sheet.Thoughts, t => Assert.True(t.MoodOffset >= 0f, t.DefName + " " + t.MoodOffset));
            Assert.Null(line.WorstThoughtLabel);
            Assert.Equal(0f, line.WorstThoughtOffset);

            thoughts.memories.TryGainMemory(DefDatabase<ThoughtDef>.GetNamed("AteWithoutTable"));
            CitizenLine after = LineOf(settlement, pawn);
            Assert.NotNull(after.WorstThoughtLabel);
            Assert.True(after.WorstThoughtOffset < 0f);
        }

        [Fact]
        public void Every_row_on_the_roster_names_the_top_of_its_own_sheet_or_nothing()
        {
            Settlement settlement = Opened("roster-worst-thought-all");
            Pawn insultedPawn = settlement.Citizens.First(p => p.Spawned && p.needs?.mood != null);
            insultedPawn.needs.mood!.thoughts.memories.TryGainMemory(DefDatabase<ThoughtDef>.GetNamed("Insulted"));

            int named = 0;
            foreach (CitizenLine line in GodViewSnapshot.CitizensOf(settlement.tile)!.Citizens)
            {
                CitizenView sheet = GodViewSnapshot.Citizen(line.ThingId)!;
                ThoughtLine? top = sheet.Thoughts.Count > 0 && sheet.Thoughts[0].MoodOffset < 0f ? sheet.Thoughts[0] : null;
                if (top == null)
                {
                    Assert.Null(line.WorstThoughtLabel);
                    Assert.Equal(0f, line.WorstThoughtOffset);
                }
                else
                {
                    named++;
                    Assert.Equal(top.Label, line.WorstThoughtLabel);
                    Assert.Equal(top.MoodOffset, line.WorstThoughtOffset, 3);
                }
            }
            Assert.True(named >= 1, "The insulted citizen at least has something weighing on them.");
        }
    }
}
