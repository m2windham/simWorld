using System.Linq;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.God.View;
using SimWorld.Health;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Pawns.Generation;
using SimWorld.Scenario;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.World;

using Xunit;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// A death letter for a child gives the child's age, and a baby who starved with nobody on their feet to feed
    /// them says so. A playtest's town ended with three infants dying of malnutrition beside five thousand units
    /// of food, after the last adults bled out; the letters read "has died of malnutrition" and nothing else, and
    /// an engagement review took it for the simulation losing the food. Adults' letters are unchanged.
    /// </summary>
    [Collection("GlobalDefs")]
    public class ChildDeathLetterTests : ContentTestBase
    {
        public ChildDeathLetterTests(CoreContentFixture content) : base(content)
        {
            NameUseChecker.Clear();
        }

        private static Hediff Starving(Pawn p) => HediffMaker.MakeHediff(HediffDefOf.Malnutrition, p);

        [Fact]
        public void An_adults_letter_gains_nothing()
        {
            Pawn adult = NewHuman("Elder");
            adult.ageTracker.ageBiologicalTicks = 40L * GenDate.TicksPerYear;
            Assert.Equal("", StorytellerDeathEvents.ChildNote(adult, Starving(adult)));
        }

        [Fact]
        public void A_childs_letter_gives_the_age()
        {
            Pawn child = NewHuman("Pip");
            child.ageTracker.ageBiologicalTicks = 6L * GenDate.TicksPerYear;
            Assert.Equal(" Pip was 6 years old.", StorytellerDeathEvents.ChildNote(child, null));

            child.ageTracker.ageBiologicalTicks = 1L * GenDate.TicksPerYear + 5;
            string one = StorytellerDeathEvents.ChildNote(child, null);
            Assert.True(one == " Pip was 1 year old." || one == " Pip was a baby.", one);
        }

        [Fact]
        public void A_baby_who_starved_alone_is_said_to_have_had_nobody_to_feed_them()
        {
            Pawn baby = PawnGenerator.GenerateNewborn(PawnKindDefOf.Tribesperson, faction: null);
            Assert.True(baby.health.LifeStageForcesDowned);
            string note = StorytellerDeathEvents.ChildNote(baby, Starving(baby));
            Assert.Contains("was a baby.", note);
            Assert.Contains("No one was left on their feet to feed them.", note);

            // Starving is the only cause that sentence belongs to.
            Assert.DoesNotContain("No one was left", StorytellerDeathEvents.ChildNote(baby, null));
        }

        [Fact]
        public void A_baby_with_an_adult_on_their_feet_nearby_gets_no_such_sentence()
        {
            Game game = Game.NewGame(ScenarioDefOf.TribalStart.scenario, "child-letter", subdivisionOverride: 3, soloStart: true, bandSize: 20);
            Settlement town = game.World!.worldObjects.OfType<Settlement>().First();
            GodCommands.OpenSettlement(town.tile);
            global::SimWorld.Map.Map map = town.InteriorMap!;
            Pawn baby = PawnGenerator.GenerateNewborn(PawnKindDefOf.Tribesperson, faction: town.faction);
            town.AddCitizen(baby);
            Pawn grown = map.mapPawns.AllPawnsSpawned.First(p => p.RaceProps.Humanlike && p.Faction == town.faction && !p.Downed);
            GenSpawn.Spawn(baby, grown.Position, map);

            string note = StorytellerDeathEvents.ChildNote(baby, Starving(baby));
            Assert.Contains("was a baby.", note);
            Assert.DoesNotContain("No one was left", note);
        }
    }
}
