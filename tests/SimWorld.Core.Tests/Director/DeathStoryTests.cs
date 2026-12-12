using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Health;
using SimWorld.Letters;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;

using Xunit;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// Lane L4 (stories and feedback blueprints B; stories G): a death letter says what killed them without the
    /// severity tag, where the wound came from, and who they were; the third death of one occasion in a day
    /// becomes one casualty list; a falling stone wall is heavier to be under than a wooden one.
    /// </summary>
    [Collection("GlobalDefs")]
    public class DeathStoryTests : ContentTestBase
    {
        public DeathStoryTests(CoreContentFixture content) : base(content)
        {
            NameUseChecker.Clear();
            DeathCasualtyList.Clear();
        }

        private static Pawn Adult(string name, int years)
        {
            Pawn p = NewHuman(name);
            p.ageTracker.ageBiologicalTicks = (long)years * GenDate.TicksPerYear;
            return p;
        }

        [Fact]
        public void A_death_letter_names_the_cause_without_its_severity_and_gives_the_age()
        {
            Pawn ivo = Adult("Ivo", 34);
            Hediff loss = HediffMaker.MakeHediff(HediffDefOf.BloodLoss, ivo);
            loss.Severity = 1f;
            string text = StorytellerDeathEvents.DeathLetterText(ivo, null, loss);
            Assert.StartsWith("Ivo has died of blood loss.", text);
            Assert.DoesNotContain("(", text);
            Assert.Contains("Ivo was 34", text);
        }

        [Fact]
        public void A_wound_from_a_raid_says_so()
        {
            Pawn ivo = Adult("Ivo", 34);
            Hediff loss = HediffMaker.MakeHediff(HediffDefOf.BloodLoss, ivo);
            loss.sourceIncident = "RaidEnemy";
            string text = StorytellerDeathEvents.DeathLetterText(ivo, null, loss);
            Assert.Contains("The wounds were taken in the raid of day 0.", text);
        }

        [Fact]
        public void The_third_death_of_a_day_turns_the_letters_into_one_casualty_list()
        {
            var dead = new List<Pawn> { Adult("Ivo", 34), Adult("Quill", 51), Adult("Tobin", 19), Adult("Wren", 40), Adult("Holt", 22) };
            Assert.False(DeathCasualtyList.TakeIntoList(dead[0], "RaidEnemy", "the raid of day 0"));
            Assert.False(DeathCasualtyList.TakeIntoList(dead[1], "RaidEnemy", "the raid of day 0"));
            for (int i = 2; i < dead.Count; i++)
                Assert.True(DeathCasualtyList.TakeIntoList(dead[i], "RaidEnemy", "the raid of day 0"));

            List<Letter> lists = Find.LetterStack.LettersListForReading.Where(l => l.label.StartsWith("Deaths:")).ToList();
            Letter list = Assert.Single(lists);
            Assert.Equal("Deaths: the raid of day 0", list.label);
            // The three named are the eldest here (no office, no founder): Quill, Wren, Ivo; the rest counted.
            Assert.StartsWith("Five of your people have died of the raid of day 0: Quill, 51; Wren, 40; Ivo, 34; and two more.", list.text);

            // Another occasion the same day is its own count.
            Assert.False(DeathCasualtyList.TakeIntoList(Adult("Kel", 30), "ManhunterPack", "the attack of maddened beasts on day 0"));
        }

        [Fact]
        public void A_falling_stone_wall_is_heavier_to_be_under_than_a_wooden_one()
        {
            ThingDef wall = DefDatabase<ThingDef>.GetNamed("Wall");
            float stone = IncidentWorker_Earthquake.MasonryWeight(wall, DefDatabase<ThingDef>.GetNamed("BlocksGranite"));
            float metal = IncidentWorker_Earthquake.MasonryWeight(wall, DefDatabase<ThingDef>.GetNamed("Steel"));
            float wood = IncidentWorker_Earthquake.MasonryWeight(wall, DefDatabase<ThingDef>.GetNamed("WoodLog"));
            float bed = IncidentWorker_Earthquake.MasonryWeight(DefDatabase<ThingDef>.GetNamed("Bed"), DefDatabase<ThingDef>.GetNamed("WoodLog"));
            Assert.True(stone > metal && metal > wood && wood > 0f, $"{stone} {metal} {wood}");
            Assert.Equal(0f, bed);
            Assert.Equal(1f, IncidentWorker_Earthquake.MasonryWeight(DefDatabase<ThingDef>.GetNamed("WallEarth"), null));
        }
    }
}
