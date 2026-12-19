using System.Collections.Generic;
using System.Linq;

using SimWorld.Director;
using SimWorld.Sim;
using SimWorld.Tests.Content;

using Xunit;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// Lane L4 (stories blueprint E, tension blueprint C6): the curator marks what makes a run worth telling
    /// (a comeback, a close call) and stops marking the first of the kinds every run has by the dozen.
    /// </summary>
    [Collection("GlobalDefs")]
    public class StoryArcTests : ContentTestBase
    {
        public StoryArcTests(CoreContentFixture content) : base(content)
        {
        }

        [Fact]
        public void A_people_who_fall_by_a_third_and_recover_make_a_comeback_once()
        {
            var arc = new ArcWatch();
            Assert.Null(arc.Observe(0, 12));
            Assert.Null(arc.Observe(GenDate.TicksPerDay * 70, 7)); // the raid of day 70
            Assert.True(arc.Fallen);
            Assert.Null(arc.Observe(GenDate.TicksPerDay * 90, 5));
            Assert.Null(arc.Observe(GenDate.TicksPerDay * 200, 11));

            string? line = arc.Observe(GenDate.TicksPerDay * 300, 12);
            Assert.NotNull(line);
            Assert.StartsWith("Comeback:", line);
            Assert.Contains("day 71", line); // tick 70 days in is the 71st day: the player counts from day 1
            Assert.Contains("fallen to 5", line);
            Assert.Null(arc.Observe(GenDate.TicksPerDay * 301, 12));
            Assert.Equal(1, arc.Comebacks);
        }

        [Fact]
        public void A_small_band_losing_one_is_not_a_fall()
        {
            var arc = new ArcWatch();
            arc.Observe(0, 4);
            arc.Observe(1, 2);
            Assert.False(arc.Fallen);
        }

        [Fact]
        public void The_arc_and_founders_round_trip()
        {
            var arc = new ArcWatch();
            arc.RecordFounders(new[] { 3, 5, 8 });
            arc.Observe(0, 12);
            arc.Observe(GenDate.TicksPerDay * 70, 6);

            string xml = Scribe.SaveToString(arc, "arc");
            ArcWatch loaded = Scribe.Load<ArcWatch>(xml, "arc", out IReadOnlyList<string> errors);
            Assert.Empty(errors);
            Assert.True(loaded.Fallen);
            Assert.Equal(12, loaded.Peak);
            Assert.True(loaded.IsFounder(5));
            Assert.False(loaded.IsFounder(4));
            Assert.Equal(2, loaded.FoundersLiving(id => id != 8));
            Assert.NotNull(loaded.Observe(GenDate.TicksPerDay * 200, 12));
        }

        [Fact]
        public void A_close_call_is_written_only_when_it_is_the_closest_yet()
        {
            Assert.True(CloseCalls.Note("Test", 2f, "the first."));
            Assert.False(CloseCalls.Note("Test", 1.5f, "not as close."));
            Assert.True(CloseCalls.Note("Test", 3f, "closer."));
            List<string> lines = Find.Storyteller.Chronicle.Select(e => e.incidentDefName).Where(l => l.StartsWith("Close call:")).ToList();
            Assert.Equal(2, lines.Count);
            Assert.True(Find.Storyteller.Chronicle.Last().isMoment);
        }

        [Fact]
        public void An_outnumbered_raid_held_is_a_close_call_and_a_slaughter_is_not()
        {
            Assert.True(CloseCalls.NoteRaidHeld("Steel Vale", raiders: 14, defenders: 6, ourDowned: 1, ourDead: 0, tick: GenDate.TicksPerDay * 70));
            Assert.Contains("6 held off 14 of Steel Vale on day 71", Find.Storyteller.Chronicle.Last().incidentDefName);
            Assert.False(CloseCalls.NoteRaidHeld("Steel Vale", raiders: 30, defenders: 6, ourDowned: 6, ourDead: 5, tick: 0));
        }

        [Fact]
        public void The_close_call_ledger_round_trips()
        {
            var ledger = new CloseCallLedger();
            ledger.Beats("A", 2f);
            ledger.Beats("B", 0.5f);
            string xml = Scribe.SaveToString(ledger, "calls");
            CloseCallLedger loaded = Scribe.Load<CloseCallLedger>(xml, "calls", out IReadOnlyList<string> errors);
            Assert.Empty(errors);
            Assert.Equal(2f, loaded.Closest("A"));
            Assert.Equal(0.5f, loaded.Closest("B"));
            Assert.False(loaded.Beats("A", 1.9f));
        }

        [Fact]
        public void The_first_of_a_routine_kind_is_not_a_moment_but_a_first_death_still_is()
        {
            ChronicleEntry research = Find.Storyteller.RecordChronicle("Research finished: pottery.");
            Assert.False(research.isMoment);
            ChronicleEntry edict = Find.Storyteller.RecordChronicle("Edict issued: rationing.");
            Assert.False(edict.isMoment);
            ChronicleEntry wedding = Find.Storyteller.RecordChronicle("Wedding: Ines and Holt wed.");
            Assert.True(wedding.isMoment);
        }

        [Fact]
        public void The_curator_round_trips_its_arc_and_close_calls()
        {
            CloseCalls.Note("Test", 2f, "kept.");
            Find.Storyteller.moments.Arc.RecordFounders(new[] { 1, 2 });
            string xml = Scribe.SaveToString(Find.Storyteller.moments, "moments");
            MomentCurator loaded = Scribe.Load<MomentCurator>(xml, "moments", out IReadOnlyList<string> errors);
            Assert.Empty(errors);
            Assert.Equal(2f, loaded.CloseCallRecords.Closest("Test"));
            Assert.True(loaded.Arc.IsFounder(2));
        }
    }
}
