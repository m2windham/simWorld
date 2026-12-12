using System.Linq;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Economy;
using SimWorld.God.View;
using SimWorld.Health;
using SimWorld.Offices;
using SimWorld.Pawns;
using SimWorld.Scenario;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.Work;
using SimWorld.World;

using Xunit;

using Letter = global::SimWorld.Letters.Letter;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// Lane L7, onboarding C2 and C3: one letter the first time each thing a new player has to learn happens, and
    /// the founding council composed from live state. Each lesson is taught once and names the people, the
    /// numbers and the lever.
    /// </summary>
    public class FirstLessonsTests : ContentTestBase
    {
        public FirstLessonsTests(CoreContentFixture content) : base(content)
        {
            CorpseDefGenerator.EnsureGenerated();
            NameUseChecker.Clear();
        }

        private static Game NewSoloGame(string seed) =>
            Game.NewGame(ScenarioDefOf.TribalStart.scenario, seed, subdivisionOverride: 3, soloStart: true, bandSize: 20);

        private static Letter[] Letters(string label) =>
            Find.LetterStack.LettersListForReading.Where(l => l.label == label).ToArray();

        [Fact]
        public void The_first_council_names_who_leads_what_the_age_asks_and_the_lever()
        {
            Game game = NewSoloGame("lessons-founding");
            OfficeManager.ReconcileWorld(Find.World!);
            Settlement seat = game.CivilizationTarget.Seat!;
            Pawn? elder = OfficeManager.HolderIn(OfficeDefOf.Elder, seat.Citizens);
            Assert.NotNull(elder);

            var lessons = new FirstLessons();
            lessons.Tick(game.CivilizationTarget);
            lessons.Tick(game.CivilizationTarget);

            Letter council = Assert.Single(Letters(FirstLessons.FoundingLabel));
            Assert.Contains(seat.name, council.text);
            Assert.Contains(elder!.Label, council.text);
            Assert.Contains("sleep under their own roof", council.text);
            Assert.Contains("raise the roofs", council.text);
            Assert.Contains("studies next", council.text);
        }

        [Fact]
        public void The_first_council_waits_for_an_elder_but_not_forever_and_never_comes_late()
        {
            Game game = NewSoloGame("lessons-founding-wait");
            var lessons = new FirstLessons();
            lessons.Tick(game.CivilizationTarget);
            Assert.Empty(Letters(FirstLessons.FoundingLabel));

            Find.TickManager.DebugSetTicksGame(FirstLessons.FoundingWaitTicks);
            lessons.Tick(game.CivilizationTarget);
            Assert.Single(Letters(FirstLessons.FoundingLabel));

            var late = new FirstLessons();
            Find.TickManager.DebugSetTicksGame(FirstLessons.FoundingLatestTicks + 1);
            late.Tick(game.CivilizationTarget);
            Assert.True(late.FoundingDone);
            Assert.Single(Letters(FirstLessons.FoundingLabel));
        }

        [Fact]
        public void The_first_caravan_is_explained_once_with_its_stay()
        {
            Game game = NewSoloGame("lessons-caravan");
            Settlement seat = game.CivilizationTarget.Seat!;
            var lessons = AllTaughtBut(caravan: true);
            lessons.Tick(game.CivilizationTarget);
            Assert.Empty(Letters(FirstLessons.CaravanLabel));

            TraderKindDef kind = DefDatabase<TraderKindDef>.AllDefsListForReading.First();
            Assert.NotNull(TraderArrival.Land(seat, kind, null, Enumerable.Empty<(ThingDef, int)>(), new RandomStream(1)));
            lessons.Tick(game.CivilizationTarget);
            lessons.Tick(game.CivilizationTarget);

            Letter letter = Assert.Single(Letters(FirstLessons.CaravanLabel));
            Assert.Contains(seat.name, letter.text);
            Assert.Contains(" day", letter.text);
            Assert.Contains("gift", letter.text);
        }

        [Fact]
        public void A_wound_gone_bad_names_the_patient_and_who_would_tend_it()
        {
            Game game = NewSoloGame("lessons-wound");
            Settlement seat = game.CivilizationTarget.Seat!;
            Pawn patient = seat.Citizens.First(p => !p.Dead);
            foreach (Pawn p in seat.Citizens) p.workSettings?.SetPriority(WorkTypeDefOf.Doctor, 0);
            var lessons = AllTaughtBut(wound: true);

            Hediff infection = patient.health.AddHediff(HediffDefOf.WoundInfection);
            infection.Severity = 0.1f;
            lessons.Tick(game.CivilizationTarget);
            Assert.Empty(Letters(FirstLessons.WoundLabel));

            infection.Severity = 0.5f;
            lessons.Tick(game.CivilizationTarget);
            lessons.Tick(game.CivilizationTarget);

            Letter letter = Assert.Single(Letters(FirstLessons.WoundLabel));
            Assert.Contains(patient.Label, letter.text);
            Assert.Contains("Nobody", letter.text);
            Assert.Contains(WorkTypeDefOf.Doctor.gerundLabel!, letter.text);
        }

        [Fact]
        public void A_band_mostly_in_the_open_after_its_first_days_is_shown_the_roof_edict()
        {
            Game game = NewSoloGame("lessons-roofs");
            GodCommands.OpenSettlement(game.CivilizationTarget.Seat!.tile);
            var lessons = AllTaughtBut(unhoused: true);
            lessons.Tick(game.CivilizationTarget);
            Assert.Empty(Letters(FirstLessons.UnhousedLabel));

            Find.TickManager.DebugSetTicksGame(FirstLessons.UnhousedLessonDay * GenDate.TicksPerDay);
            lessons.Tick(game.CivilizationTarget);

            Letter letter = Assert.Single(Letters(FirstLessons.UnhousedLabel));
            Assert.Contains("sleep in the open", letter.text);
            Assert.Contains("raise the roofs", letter.text);
        }

        [Fact]
        public void The_first_edict_to_lapse_says_its_cooldown_and_how_edicts_end()
        {
            Game game = NewSoloGame("lessons-edict");
            var lessons = AllTaughtBut(edict: true);
            global::SimWorld.God.EdictDef roofs = DefDatabase<global::SimWorld.God.EdictDef>.GetNamed("RaiseTheRoofs");
            Find.Storyteller.RecordChronicle("Edict ran its course: " + roofs.LabelCap + ".");
            lessons.Tick(game.CivilizationTarget);
            lessons.Tick(game.CivilizationTarget);

            Letter letter = Assert.Single(Letters(FirstLessons.EdictLabel));
            Assert.Contains(roofs.LabelCap, letter.text);
            Assert.Contains(((int)roofs.cooldownDays).ToString(System.Globalization.CultureInfo.InvariantCulture) + " days", letter.text);
            Assert.Contains("rescind", letter.text);
        }

        [Fact]
        public void Lessons_taught_survive_a_save_and_a_save_from_before_them_teaches_nothing_late()
        {
            var lessons = AllTaughtBut(caravan: true, wound: true);
            var season = new RaidingSeason();
            FirstLessons read = Scribe.Load<FirstLessons>(Scribe.SaveToString(lessons, "lessons"), "lessons");
            Assert.True(read.FoundingDone && read.UnhousedDone && read.EdictDone);
            Assert.False(read.CaravanDone);
            Assert.False(read.WoundDone);

            RaidingSeason fresh = Scribe.Load<RaidingSeason>(Scribe.SaveToString(season, "season"), "season");
            Assert.False(fresh.Lessons.FoundingDone);

            const string OldSave = "<?xml version=\"1.0\" encoding=\"utf-8\"?><savegame><season><wasLull>False</wasLull><announcedOnce>True</announcedOnce></season></savegame>";
            RaidingSeason old = Scribe.Load<RaidingSeason>(OldSave, "season");
            Assert.True(old.Lessons.FoundingDone && old.Lessons.CaravanDone && old.Lessons.WoundDone
                && old.Lessons.UnhousedDone && old.Lessons.EdictDone);
        }

        /// <summary>A pose where only the named lessons are still to teach, so each test reads one letter.</summary>
        private static FirstLessons AllTaughtBut(bool caravan = false, bool wound = false, bool unhoused = false, bool edict = false)
        {
            string xml = "<?xml version=\"1.0\" encoding=\"utf-8\"?><savegame><l><version>1</version><foundingDone>True</foundingDone>"
                + "<caravanDone>" + !caravan + "</caravanDone><woundDone>" + !wound + "</woundDone>"
                + "<unhousedDone>" + !unhoused + "</unhousedDone><edictDone>" + !edict + "</edictDone></l></savegame>";
            return Scribe.Load<FirstLessons>(xml, "l");
        }
    }
}
