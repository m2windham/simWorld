using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Factions;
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
    /// A dead town is game over, and the screen says the player did not succeed. In the few seconds between the last
    /// death and the town being marked lost (<see cref="GameEnder.CountdownTicks"/>) the player could still take
    /// "End this town's story" and get "Story complete" for a town with nobody in it; and a town whose only living
    /// soul was a raider it held captive was never marked lost at all.
    /// </summary>
    [Collection("GlobalDefs")]
    public class DeadTownEndingTests : ContentTestBase
    {
        private const int PastTheWait = GameEnder.CountdownTicks + 3 * GameEnder.CheckIntervalTicks;

        public DeadTownEndingTests(CoreContentFixture content) : base(content)
        {
        }

        private static Game NewTown(string seed) =>
            Game.NewGame(ScenarioDefOf.TribalStart.scenario, seed, subdivisionOverride: 2, soloStart: true, bandSize: 20);

        private static Settlement TownOf(Game game) => game.World!.worldObjects.OfType<Settlement>().First();

        private static void Run(Game game, int ticks)
        {
            for (int i = 0; i < ticks; i++) game.TickManager.DoSingleTick();
        }

        private static void KillAll(Settlement town, Pawn? spare = null)
        {
            foreach (Pawn p in town.Citizens.Where(p => !p.Dead && !ReferenceEquals(p, spare)).ToList())
            {
                p.health.Kill(null, null, DeathCause.Starvation);
            }
        }

        private static void ReachLastEra()
        {
            EraDef last = RunEndings.LastEra()!;
            ResearchManager research = Find.ResearchManager;
            for (int guard = 0; guard < 20 && research.CurrentEra!.order < last.order; guard++)
            {
                EraDef current = research.CurrentEra!;
                foreach (ResearchProjectDef p in research.AllProjects.Where(p => p.era == current).ToList())
                {
                    research.SetProjectFinishedForSetup(p);
                }
            }
            Assert.Same(last, research.CurrentEra);
        }

        [Fact]
        public void The_story_cannot_be_ended_once_everyone_is_dead_and_the_town_is_lost_instead()
        {
            Game game = NewTown("dead-town-ending");
            Run(game, 2 * RunStory.CheckIntervalTicks);
            ReachLastEra();
            Run(game, RunStory.CheckIntervalTicks);
            Assert.True(GodViewSnapshot.Capture().Ending.Available);

            KillAll(TownOf(game));
            // Before the ender has even counted the dead: refused.
            GodCommandResult early = GodCommands.EndStory();
            Assert.Equal(GodCommandOutcome.Refused, early.Outcome);
            Assert.Equal(RunEndings.NoOneLeftReason, early.Reason);

            // While it counts down: refused, and the snapshot does not offer it.
            Run(game, 2 * GameEnder.CheckIntervalTicks);
            Assert.True(game.GameEnder.CountingDown);
            Assert.Equal(GodCommandOutcome.Refused, GodCommands.EndStory().Outcome);
            EndingOption offer = GodViewSnapshot.Capture().Ending;
            Assert.False(offer.Available);
            Assert.Equal(RunEndings.NoOneLeftReason, offer.Reason);
            Assert.False(game.RunStory.Ended);

            Run(game, PastTheWait);
            RunRecap recap = GodViewSnapshot.Capture().Recap!;
            Assert.Equal(RecapOutcome.Lost, recap.Outcome);
            Assert.Equal("Town lost", recap.Headline);
            Assert.Equal(EndingKind.TownLost, game.RunStory.Ending);
        }

        [Fact]
        public void A_town_whose_only_living_soul_is_an_enemy_captive_is_lost()
        {
            Game game = NewTown("dead-town-captive");
            Settlement town = TownOf(game);
            Run(game, 2 * RunStory.CheckIntervalTicks);
            int peak = game.RunStory.PeakPopulation;

            Faction us = Find.FactionManager.OfPlayer!;
            var raiders = new Faction(DefDatabase<FactionDef>.GetNamed("TribalCivilization"), "Red Kin", "F_RedKin_Captive");
            Find.FactionManager.Add(raiders);
            us.SetRelationDirect(raiders, FactionRelationKind.Hostile, -100);
            Pawn captive = NewHuman("Neville");
            captive.SetFaction(raiders);
            town.AddCitizen(captive);
            Assert.Same(raiders, captive.Faction);

            Run(game, 2 * RunStory.CheckIntervalTicks);
            Assert.Equal(peak, game.RunStory.PeakPopulation);   // a prisoner is not one more townsperson

            KillAll(town, spare: captive);
            Assert.False(captive.Dead);
            Assert.Equal(0, GameEnder.LivingTownspeople(new[] { town }));
            Run(game, PastTheWait);
            Assert.True(game.GameEnder.Lost);
            Assert.Equal(RecapOutcome.Lost, GodViewSnapshot.Capture().Recap!.Outcome);
        }
    

        [Fact]
        public void A_save_taken_mid_countdown_still_names_the_town_it_marks_lost()
        {
            Game game = NewTown("dead-town-name-saved");
            Settlement town = TownOf(game);
            string name = town.name;
            Assert.False(string.IsNullOrEmpty(name));
            Run(game, 2 * GameEnder.CheckIntervalTicks);

            KillAll(town);
            // The settlement goes with its people: nothing left on the map says what the town was called.
            town.name = "";
            Run(game, 2 * GameEnder.CheckIntervalTicks);
            Assert.True(game.GameEnder.CountingDown);

            string xml = Scribe.SaveToString(game.GameEnder, "ender");
            GameEnder copy = Scribe.Load<GameEnder>(xml, "ender");
            Assert.Equal(xml, Scribe.SaveToString(copy, "ender"));
            Assert.True(copy.CountingDown);

            int now = game.TickManager.TicksGame;
            copy.Check(now, new[] { town });
            copy.Check(now + GameEnder.CountdownTicks + GameEnder.CheckIntervalTicks, new[] { town });
            Assert.True(copy.Lost);
            Assert.Equal(name, copy.LostTownName);
            Assert.Equal("The last of " + name + "'s people is gone.", copy.LostLine);
        }
    }
}
