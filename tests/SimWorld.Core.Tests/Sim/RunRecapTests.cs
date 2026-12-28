using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.God.View;
using SimWorld.Pawns;
using SimWorld.Research;
using SimWorld.Scenario;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.World;
using Xunit;

namespace SimWorld.Tests.Sim
{
    /// <summary>
    /// The end of a run as the host reads it (<see cref="GodViewSnapshot.Recap"/>, <see cref="RunStory"/>) and the
    /// player's choice to end the town's story at the last age (<see cref="GodCommands.EndStory"/>). A lost town's
    /// recap says plainly that it did not survive and what took the last of its people; the chapters are the town's
    /// ages with the day each began; the highlights are the chronicle's own moments; everything survives a save.
    /// </summary>
    [Collection("GlobalDefs")]
    public class RunRecapTests : ContentTestBase
    {
        private const int PastTheWait = GameEnder.CountdownTicks + 3 * GameEnder.CheckIntervalTicks;

        public RunRecapTests(CoreContentFixture content) : base(content)
        {
        }

        private static Game NewTown(string seed) =>
            Game.NewGame(ScenarioDefOf.TribalStart.scenario, seed, subdivisionOverride: 2, soloStart: true, bandSize: 20);

        private static Settlement TownOf(Game game) => game.World!.worldObjects.OfType<Settlement>().First();

        private static void Run(Game game, int ticks)
        {
            for (int i = 0; i < ticks; i++) game.TickManager.DoSingleTick();
        }

        private static void KillAll(Settlement town, DeathCause cause)
        {
            foreach (Pawn p in town.Citizens.Where(p => !p.Dead).ToList()) p.health.Kill(null, null, cause);
        }

        private static List<EraDef> Ladder() =>
            DefDatabase<EraDef>.AllDefsListForReading.OrderBy(e => e.order).ToList();

        /// <summary>Finishes every project of the era the town is in, as a scenario would: the town moves on to the
        /// next era without the letters (<see cref="ResearchManager.SetProjectFinishedForSetup"/>).</summary>
        private static void FinishCurrentEra()
        {
            ResearchManager research = Find.ResearchManager;
            EraDef current = research.CurrentEra!;
            foreach (ResearchProjectDef p in research.AllProjects.Where(p => p.era == current).ToList())
            {
                research.SetProjectFinishedForSetup(p);
            }
        }

        private static void ReachLastEra()
        {
            EraDef last = RunEndings.LastEra()!;
            for (int guard = 0; guard < 20 && Find.ResearchManager.CurrentEra!.order < last.order; guard++) FinishCurrentEra();
            Assert.Same(last, Find.ResearchManager.CurrentEra);
        }

        private static IEnumerable<string> PlayerText(GodViewSnapshot view)
        {
            RunRecap recap = view.Recap!;
            yield return recap.Headline;
            yield return recap.ClosingLine;
            foreach (RecapChapter c in recap.Chapters) yield return c.Label;
            foreach (RecapHighlight h in recap.Highlights)
            {
                yield return h.Title;
                yield return h.Line;
            }
            foreach (RecapPerson p in recap.People) yield return p.Line;
            foreach (RecapStat s in recap.Totals.Stats) yield return s.Label;
            yield return view.Ending.Label;
            yield return view.Ending.Reason;
        }

        [Theory]
        [InlineData(DeathCause.Starvation, RecapCause.Hunger, "Hunger took the last of them.")]
        [InlineData(DeathCause.Disease, RecapCause.Sickness, "Sickness took the last of them.")]
        [InlineData(DeathCause.Age, RecapCause.OldAge, "The last of them died of old age.")]
        public void A_lost_town_says_it_did_not_survive_and_names_what_took_the_last_of_them(
            DeathCause died, RecapCause cause, string why)
        {
            Game game = NewTown("recap-lost-" + died);
            Settlement town = TownOf(game);
            Run(game, 2 * RunStory.CheckIntervalTicks);
            KillAll(town, died);
            Run(game, PastTheWait);

            GodViewSnapshot view = GodViewSnapshot.Capture();
            Assert.True(view.TownLost);
            RunRecap recap = view.Recap!;
            Assert.Equal(RecapOutcome.Lost, recap.Outcome);
            Assert.True(recap.IsLoss);
            Assert.Equal(cause, recap.Cause);
            Assert.Equal(town.name, recap.TownName);
            Assert.Equal(town.name + " did not survive. " + why, recap.ClosingLine);
            Assert.Equal("Town lost", recap.Headline);
            Assert.Equal(view.TownLostDay, recap.EndDay);
            Assert.Equal(GameDay.Number(town.foundingTick), recap.FoundedDay);

            // The walk starts at the founding and ends with the town lost.
            Assert.Equal(RecapHighlightKind.Founding, recap.Highlights.First().Kind);
            RecapHighlight end = recap.Highlights.Last();
            Assert.Equal(RecapHighlightKind.End, end.Kind);
            Assert.Equal(view.TownLostLine, end.Line);
            Assert.Equal(view.TownLostDay, end.Day);

            Assert.Equal(20, recap.Totals.Deaths);
            Assert.Equal(died, recap.Totals.DeathsByCause[0].Cause);
            Assert.True(recap.Totals.PeakPopulation >= 20);
            Assert.False(view.Ending.Available);
            Assert.Equal("The town is gone.", view.Ending.Reason);
        }

        [Fact]
        public void Wounds_while_raiders_are_at_the_town_read_as_a_raid()
        {
            Game game = NewTown("recap-raid");
            Settlement town = TownOf(game);
            Run(game, 2 * RunStory.CheckIntervalTicks);
            Find.Storyteller.RecordChronicle(RunStory.RaidEndedPrefix + "the raiders at " + town.name + ", 9 came, 2 fell; we lost 12.");
            KillAll(town, DeathCause.Injury);
            Run(game, PastTheWait);

            RunRecap recap = GodViewSnapshot.Capture().Recap!;
            Assert.Equal(RecapCause.Raid, recap.Cause);
            Assert.EndsWith("Raiders took the last of them.", recap.ClosingLine);
            // Twelve dead to the raid: it was met, not beaten off.
            Assert.Equal(0, recap.Totals.RaidsWithstood);
        }

        [Fact]
        public void The_recap_of_a_lost_town_stays_as_it_fell_while_the_world_runs_on()
        {
            Game game = NewTown("recap-frozen");
            Run(game, 2 * RunStory.CheckIntervalTicks);
            KillAll(TownOf(game), DeathCause.Starvation);
            Run(game, PastTheWait);
            RunRecap before = GodViewSnapshot.Capture().Recap!;

            Run(game, GenDate.TicksPerDay);
            RunRecap after = GodViewSnapshot.Capture().Recap!;
            Assert.Equal(before.EndDay, after.EndDay);
            Assert.Equal(before.ClosingLine, after.ClosingLine);
            Assert.Equal(before.Totals.Deaths, after.Totals.Deaths);
            Assert.Equal(before.Highlights.Count, after.Highlights.Count);
        }

        [Fact]
        public void Chapters_are_the_ages_in_order_each_from_the_day_it_began()
        {
            Game game = NewTown("recap-ages");
            Run(game, RunStory.CheckIntervalTicks);
            EraDef start = Find.ResearchManager.CurrentEra!;
            var turned = new List<(string Era, int Tick)>();
            for (int step = 0; step < 3; step++)
            {
                Run(game, GenDate.TicksPerDay / 2);
                FinishCurrentEra();
                Run(game, RunStory.CheckIntervalTicks);
                // The record notes the turn at the next read after it, so the age began on that read's day.
                turned.Add((Find.ResearchManager.CurrentEra!.defName, game.TickManager.TicksGame));
            }

            RunRecap recap = GodViewSnapshot.Capture().Recap!;
            Assert.Equal(RecapOutcome.InProgress, recap.Outcome);
            Assert.Equal(4, recap.Chapters.Count);
            Assert.Equal(start.defName, recap.Chapters[0].EraDefName);
            Assert.Equal(recap.FoundedDay, recap.Chapters[0].StartDay);
            for (int i = 0; i < turned.Count; i++)
            {
                RecapChapter c = recap.Chapters[i + 1];
                Assert.Equal(i + 1, c.Index);
                Assert.Equal(turned[i].Era, c.EraDefName);
                Assert.Equal(GameDay.Number(turned[i].Tick), c.StartDay);
                Assert.Equal(c.StartDay, recap.Chapters[i].EndDay);
            }
            var orders = recap.Chapters.Select(c => DefDatabase<EraDef>.GetNamed(c.EraDefName!).order).ToList();
            Assert.Equal(orders.OrderBy(o => o), orders);
            Assert.Equal(4, recap.Totals.AgesReached);
            Assert.EndsWith("story goes on.", recap.ClosingLine);
            Assert.Equal("Story so far", recap.Headline);
        }

        [Fact]
        public void Highlights_come_from_real_moments_capped_and_never_twice()
        {
            Game game = NewTown("recap-highlights");
            Run(game, RunStory.CheckIntervalTicks);
            Storyteller st = Find.Storyteller;
            // Thirty firsts of their own kind, each a moment, spread over the first age.
            for (int i = 0; i < 30; i++)
            {
                st.RecordChronicle("Custom" + i + ": something happened for the first time.");
                Run(game, RunStory.CheckIntervalTicks);
            }
            // The same close call written twice, both kept as moments (every close call is one): shown once.
            st.RecordChronicle(CloseCalls.Category + ": 9 came and we held with 4.");
            st.RecordChronicle(CloseCalls.Category + ": 9 came and we held with 4.");
            // A comeback outranks an ordinary first.
            st.RecordChronicle(MomentCurator.ComebackCategory + ": your people are 12 again; they fell to 6.");
            Run(game, RunStory.CheckIntervalTicks);

            RunRecap recap = GodViewSnapshot.Capture().Recap!;
            List<RecapHighlight> drawn = recap.Highlights
                .Where(h => h.Kind != RecapHighlightKind.Founding && h.Kind != RecapHighlightKind.End).ToList();
            Assert.NotEmpty(drawn);
            Assert.True(drawn.Count <= GodViewSnapshot.MaxRecapHighlights);
            foreach (RecapChapter c in recap.Chapters)
            {
                Assert.True(c.Highlights.Count(h => h.Kind != RecapHighlightKind.Founding && h.Kind != RecapHighlightKind.End)
                    <= GodViewSnapshot.HighlightsPerAge(recap.Chapters.Count));
                Assert.Equal(c.Highlights.Select(h => h.Tick).OrderBy(t => t), c.Highlights.Select(h => h.Tick));
            }
            Assert.Equal(drawn.Count, drawn.Select(h => h.Title + "|" + h.Line).Distinct().Count());
            Assert.Single(recap.Highlights, h => h.Kind == RecapHighlightKind.CloseCall);
            Assert.Contains(drawn, h => h.Kind == RecapHighlightKind.Comeback);

            // Every highlight is a moment the chronicle kept, on its own tick.
            var momentTicks = new HashSet<int>(st.Moments.Select(m => m.tick));
            Assert.All(drawn, h => Assert.Contains(h.Tick, momentTicks));
        }

        [Fact]
        public void A_notable_death_and_the_oldest_ever_are_remembered_by_name()
        {
            Game game = NewTown("recap-people");
            Settlement town = TownOf(game);
            Run(game, RunStory.CheckIntervalTicks);
            Pawn elder = town.Citizens.First(p => !p.Dead);
            Find.Storyteller.RecordChronicle("Longevity: " + elder.Label + " is the oldest person the civilization has known.");
            Run(game, RunStory.CheckIntervalTicks);
            elder.health.Kill(null, null, DeathCause.Disease);
            Run(game, 2 * RunStory.CheckIntervalTicks);

            RunRecap recap = GodViewSnapshot.Capture().Recap!;
            RecapHighlight death = Assert.Single(recap.Highlights, h => h.Kind == RecapHighlightKind.Death);
            Assert.Equal(elder.Label, death.Person);
            Assert.Equal(elder.Label + " died", death.Title);
            Assert.Contains(elder.thingIDNumber, death.InvolvedThingIds);

            RecapPerson oldest = Assert.Single(recap.People, p => p.Role == RecapRole.LongestLived);
            Assert.Equal(elder.Label, oldest.Name);
            RecapPerson remembered = Assert.Single(recap.People, p => p.Role == RecapRole.MostRemembered);
            Assert.Equal(elder.Label, remembered.Name);
        }

        [Fact]
        public void The_ending_is_refused_before_the_last_age_with_a_reason_and_taken_at_it()
        {
            Game game = NewTown("recap-ending");
            Run(game, RunStory.CheckIntervalTicks);

            EndingOption before = GodViewSnapshot.Capture().Ending;
            Assert.False(before.Available);
            Assert.Equal(RecapEnding.None, before.Kind);
            Assert.Equal("End this town's story", before.Label);
            Assert.Equal("Reach the Exotic age first.", before.Reason);
            GodCommandResult refused = GodCommands.EndStory();
            Assert.Equal(GodCommandOutcome.Refused, refused.Outcome);
            Assert.Equal(before.Reason, refused.Reason);
            Assert.False(game.RunStory.Ended);

            ReachLastEra();
            Run(game, RunStory.CheckIntervalTicks);
            EndingOption offered = GodViewSnapshot.Capture().Ending;
            Assert.True(offered.Available);
            Assert.Equal(RecapEnding.LastAge, offered.Kind);

            GodCommandResult done = GodCommands.EndStory();
            Assert.Equal(GodCommandOutcome.Done, done.Outcome);
            Assert.Equal("The story of " + TownOf(game).name + " ends here.", done.Reason);
            int endedTick = game.TickManager.TicksGame;

            RunRecap recap = GodViewSnapshot.Capture().Recap!;
            Assert.Equal(RecapOutcome.Ended, recap.Outcome);
            Assert.Equal(RecapEnding.LastAge, recap.Ending);
            Assert.False(recap.IsLoss);
            Assert.Equal("Story complete", recap.Headline);
            Assert.Equal(GameDay.Number(endedTick), recap.EndDay);
            Assert.Equal(RunEndings.LastEra()!.defName, recap.Chapters.Last().EraDefName);
            Assert.StartsWith(TownOf(game).name + " rose through " + recap.Chapters.Count + " ages", recap.ClosingLine);
            Assert.Equal(RecapHighlightKind.End, recap.Highlights.Last().Kind);

            // Taking it again changes nothing; the world keeps running, and the story stays where it ended.
            Assert.Equal(GodCommandOutcome.NoChange, GodCommands.EndStory().Outcome);
            Run(game, GenDate.TicksPerDay / 2);
            Assert.Equal(recap.EndDay, GodViewSnapshot.Capture().Recap!.EndDay);
            Assert.Equal(RecapOutcome.Ended, GodViewSnapshot.Capture().Recap!.Outcome);
            Assert.Equal("The story has already ended.", GodViewSnapshot.Capture().Ending.Reason);
        }

        [Fact]
        public void An_ended_story_and_its_ages_round_trip_through_a_save()
        {
            Game game = NewTown("recap-save-ended");
            Run(game, RunStory.CheckIntervalTicks);
            FinishCurrentEra();
            Run(game, RunStory.CheckIntervalTicks);
            ReachLastEra();
            Assert.Equal(GodCommandOutcome.Done, GodCommands.EndStory().Outcome);
            RunRecap saved = GodViewSnapshot.Capture().Recap!;

            string xml = Scribe.SaveToString(game, "game");
            Game loaded = Scribe.Load<Game>(xml, "game", out IReadOnlyList<string> errors, Content.Database);
            Assert.Empty(errors);
            Assert.True(loaded.RunStory.Ended);
            Assert.Equal(EndingKind.LastAge, loaded.RunStory.Ending);

            RunRecap back = GodViewSnapshot.Capture().Recap!;
            Assert.Equal(saved.ClosingLine, back.ClosingLine);
            Assert.Equal(saved.EndDay, back.EndDay);
            Assert.Equal(saved.Chapters.Select(c => (c.EraDefName, c.StartDay)), back.Chapters.Select(c => (c.EraDefName, c.StartDay)));
            Assert.Equal(saved.Totals.Stats.Select(s => s.Value), back.Totals.Stats.Select(s => s.Value));
            Assert.Equal(saved.Highlights.Select(h => h.Title), back.Highlights.Select(h => h.Title));
        }

        [Fact]
        public void A_lost_towns_recap_round_trips_through_a_save()
        {
            Game game = NewTown("recap-save-lost");
            Run(game, 2 * RunStory.CheckIntervalTicks);
            KillAll(TownOf(game), DeathCause.Starvation);
            Run(game, PastTheWait);
            RunRecap saved = GodViewSnapshot.Capture().Recap!;

            Game loaded = Scribe.Load<Game>(Scribe.SaveToString(game, "game"), "game", out IReadOnlyList<string> errors, Content.Database);
            Assert.Empty(errors);
            RunRecap back = GodViewSnapshot.Capture().Recap!;
            Assert.Equal(RecapOutcome.Lost, back.Outcome);
            Assert.Equal(saved.ClosingLine, back.ClosingLine);
            Assert.Equal(RecapCause.Hunger, back.Cause);
            Assert.Equal(saved.Totals.Deaths, back.Totals.Deaths);
            Assert.True(loaded.RunStory.Ended);
        }

        [Fact]
        public void The_run_story_round_trips_byte_for_byte()
        {
            Game game = NewTown("recap-scribe");
            Run(game, RunStory.CheckIntervalTicks);
            FinishCurrentEra();
            Run(game, 2 * RunStory.CheckIntervalTicks);
            game.RunStory.NoteBuilt();

            string xml = Scribe.SaveToString(game.RunStory, "story");
            RunStory copy = Scribe.Load<RunStory>(xml, "story");
            Assert.Equal(xml, Scribe.SaveToString(copy, "story"));
            Assert.Equal(game.RunStory.Ages.Count, copy.Ages.Count);
            Assert.Equal(1, copy.Built);
            Assert.True(copy.Begun);
        }

        [Fact]
        public void No_recap_line_names_a_banned_term()
        {
            Game game = NewTown("recap-text");
            Settlement town = TownOf(game);
            Run(game, RunStory.CheckIntervalTicks);
            FinishCurrentEra();
            Run(game, RunStory.CheckIntervalTicks);
            Find.Storyteller.RecordChronicle(CloseCalls.Category + ": 9 came and we held with 4.");
            KillAll(town, DeathCause.Exposure);
            Run(game, PastTheWait);

            GodViewSnapshot view = GodViewSnapshot.Capture();
            var offences = PlayerText(view).Where(t => PlayerTextTerms.Find(t).Count > 0).ToList();
            Assert.Empty(offences);
            Assert.All(PlayerText(view), t => Assert.False(string.IsNullOrWhiteSpace(t)));
        }

        [Fact]
        public void Before_a_game_there_is_no_recap_and_no_ending()
        {
            Find.CurrentGame = null;
            Assert.Equal(GodCommandOutcome.Refused, GodCommands.EndStory().Outcome);
            (EndingKind kind, string reason) = RunEndings.Offer();
            Assert.Equal(EndingKind.None, kind);
            Assert.Equal("No game running.", reason);
        }
    }
}
