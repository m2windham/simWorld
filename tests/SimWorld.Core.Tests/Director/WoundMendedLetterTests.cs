using System.Linq;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Health;
using SimWorld.Pawns;
using SimWorld.Scenario;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.World;

using Xunit;

using Letter = global::SimWorld.Letters.Letter;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// The wound lesson is followed to its end (round 4, rusher seed 101: "A wound has gone bad" for Quarrymore on day
    /// 27, "kills within a few days", and then nothing). A mending is told once; a death has its own letter, so the
    /// lesson adds none.
    /// </summary>
    public class WoundMendedLetterTests : ContentTestBase
    {
        public WoundMendedLetterTests(CoreContentFixture content) : base(content)
        {
            CorpseDefGenerator.EnsureGenerated();
            NameUseChecker.Clear();
        }

        private static Letter[] Letters(string label) =>
            Find.LetterStack.LettersListForReading.Where(l => l.label == label).ToArray();

        private static (Game Game, Pawn Patient, Hediff Infection, FirstLessons Lessons) Warned(string seed)
        {
            Game game = Game.NewGame(ScenarioDefOf.TribalStart.scenario, seed, subdivisionOverride: 3, soloStart: true, bandSize: 20);
            Settlement seat = game.CivilizationTarget.Seat!;
            Pawn patient = seat.Citizens.First(p => !p.Dead);
            const string Xml = "<?xml version=\"1.0\" encoding=\"utf-8\"?><savegame><l><version>1</version><foundingDone>True</foundingDone>"
                + "<caravanDone>True</caravanDone><woundDone>False</woundDone><unhousedDone>True</unhousedDone><edictDone>True</edictDone></l></savegame>";
            FirstLessons lessons = Scribe.Load<FirstLessons>(Xml, "l");
            Hediff infection = patient.health.AddHediff(HediffDefOf.WoundInfection);
            infection.Severity = 0.5f;
            lessons.Tick(game.CivilizationTarget);
            Assert.Single(Letters(FirstLessons.WoundLabel));
            return (game, patient, infection, lessons);
        }

        [Fact]
        public void A_mended_wound_is_told_once_with_nobody_having_dressed_it()
        {
            (Game game, Pawn patient, Hediff infection, FirstLessons lessons) = Warned("mend-untended");
            lessons.Tick(game.CivilizationTarget);
            Assert.Empty(Letters(FirstLessons.WoundMendedLabel));

            patient.health.RemoveHediff(infection);
            lessons.Tick(game.CivilizationTarget);
            // The same day an infection is warned of, it is not told as mended (round 5, hands-off seed 101, day 69).
            Assert.Empty(Letters(FirstLessons.WoundMendedLabel));

            Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame + FirstLessons.MinMendTicks);
            lessons.Tick(game.CivilizationTarget);
            lessons.Tick(game.CivilizationTarget);

            Letter letter = Assert.Single(Letters(FirstLessons.WoundMendedLabel));
            Assert.StartsWith(patient.Label + "'s ", letter.text);
            Assert.Contains("has mended", letter.text);
            Assert.Contains("came through it", letter.text);
            Assert.DoesNotContain("Nobody dressed it", letter.text);
        }

        [Fact]
        public void A_dressed_wound_that_mends_says_it_was_dressed()
        {
            Assert.EndsWith("Someone cleaned and dressed it in time.", FirstLessons.MendedText("Quarrymore", "left leg", tended: true));
            Assert.StartsWith("Quarrymore's left leg has mended", FirstLessons.MendedText("Quarrymore", "left leg", tended: true));
            Assert.StartsWith("Quarrymore's wound has mended", FirstLessons.MendedText("Quarrymore", string.Empty, tended: false));
        }

        [Fact]
        public void A_death_is_left_to_its_own_letter()
        {
            (Game game, Pawn patient, Hediff infection, FirstLessons lessons) = Warned("mend-death");
            patient.health.Kill(null, infection);
            lessons.Tick(game.CivilizationTarget);
            patient.health.RemoveHediff(infection);
            lessons.Tick(game.CivilizationTarget);
            Assert.Empty(Letters(FirstLessons.WoundMendedLabel));
        }

        [Fact]
        public void The_watch_survives_a_save()
        {
            (Game game, Pawn patient, Hediff infection, FirstLessons lessons) = Warned("mend-save");
            string xml = Scribe.SaveToString(lessons, "l");
            Assert.Contains("woundPatient", xml);
            FirstLessons read = Scribe.Load<FirstLessons>(xml, "l");
            Assert.True(read.WoundDone);
        }
    }
}
