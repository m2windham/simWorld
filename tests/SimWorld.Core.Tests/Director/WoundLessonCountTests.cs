using System.Linq;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Health;
using SimWorld.Letters;
using SimWorld.Pawns;
using SimWorld.Scenario;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.Work;
using SimWorld.World;

using Xunit;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// The wound lesson counts only the people who could tend the wound (round 4, builder seed 99 day 281: "46 people
    /// do doctoring" in a town with infants in it). A baby or someone laid up is no pair of hands.
    /// </summary>
    [Collection("GlobalDefs")]
    public class WoundLessonCountTests : ContentTestBase
    {
        public WoundLessonCountTests(CoreContentFixture content) : base(content)
        {
            CorpseDefGenerator.EnsureGenerated();
            NameUseChecker.Clear();
        }

        [Fact]
        public void Babies_are_not_counted_among_those_who_could_tend_the_wound()
        {
            Game game = Game.NewGame(ScenarioDefOf.TribalStart.scenario, "wound-count", subdivisionOverride: 3, soloStart: true, bandSize: 20);
            Settlement seat = game.CivilizationTarget.Seat!;
            Pawn patient = seat.Citizens.First(p => !p.Dead);
            Pawn baby = seat.Citizens.First(p => !p.Dead && p != patient);
            baby.ageTracker.DebugSetAge(0.5f);
            Assert.Equal(DevelopmentalStage.Baby, baby.ageTracker.CurLifeStage!.developmentalStage);
            foreach (Pawn p in seat.Citizens) p.workSettings?.SetPriority(WorkTypeDefOf.Doctor, 3);

            Assert.True(baby.workSettings!.EverWork);
            Assert.True(baby.workSettings.GetPriority(WorkTypeDefOf.Doctor) > 0);
            Assert.False(FirstLessons.CanTend(baby, patient, WorkTypeDefOf.Doctor));
            Assert.False(FirstLessons.CanTend(patient, patient, WorkTypeDefOf.Doctor));
            int hands = seat.Citizens.Count(p => FirstLessons.CanTend(p, patient, WorkTypeDefOf.Doctor)
                && p.workSettings!.GetPriority(WorkTypeDefOf.Doctor) > 0);
            Assert.True(hands > 0);
            Assert.True(hands < seat.Citizens.Count - 1);

            Hediff infection = patient.health.AddHediff(HediffDefOf.WoundInfection);
            infection.Severity = 0.5f;
            string text = FirstLessons.WoundText(patient, infection, seat);
            Assert.Contains("\n\n" + hands + (hands == 1 ? " person does " : " people do "), text);
        }
    }
}
