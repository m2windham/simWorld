using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.God.View;
using SimWorld.Health;
using SimWorld.Pawns;
using SimWorld.Scenario;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.World;
using Xunit;

namespace SimWorld.Tests.Sim
{
    /// <summary>
    /// What took the last of a lost town's people is read from the month before its fall, the weather included. A
    /// town that lost many to a hard winter years ago and its last people to a summer's heat died of the heat; the
    /// screen used to weigh the whole run's cold against its heat, and named the winter.
    /// </summary>
    [Collection("GlobalDefs")]
    public class RecapCauseOfLossTests : ContentTestBase
    {
        private const int PastTheWait = GameEnder.CountdownTicks + 3 * GameEnder.CheckIntervalTicks;

        public RecapCauseOfLossTests(CoreContentFixture content) : base(content)
        {
        }

        private static Game NewTown(string seed) =>
            Game.NewGame(ScenarioDefOf.TribalStart.scenario, seed, subdivisionOverride: 2, soloStart: true, bandSize: 20);

        private static void Run(Game game, int ticks)
        {
            for (int i = 0; i < ticks; i++) game.TickManager.DoSingleTick();
        }

        private static void DieOf(Pawn p, HediffDef harm)
        {
            Hediff h = p.health.AddHediff(harm);
            h.Severity = 0.1f;
            p.health.Kill(null, h, DeathCause.Exposure);
            Assert.True(p.Dead);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void The_weather_that_took_the_last_of_them_is_the_months_not_the_runs(bool lastToHeat)
        {
            Game game = NewTown("recap-weather-" + lastToHeat);
            Settlement town = game.World!.worldObjects.OfType<Settlement>().First();
            Run(game, 2 * RunStory.CheckIntervalTicks);
            List<Pawn> people = town.Citizens.Where(p => !p.Dead).ToList();
            HediffDef early = lastToHeat ? TemperatureDefOf.Hypothermia : TemperatureDefOf.Heatstroke;
            HediffDef late = lastToHeat ? TemperatureDefOf.Heatstroke : TemperatureDefOf.Hypothermia;

            // Most of the town to one weather, long before the end.
            foreach (Pawn p in people.Take(people.Count - 3)) DieOf(p, early);
            Find.TickManager.DebugSetTicksGame(Find.TickManager.TicksGame
                + (GodViewSnapshot.LossCauseWindowDays + 10) * GenDate.TicksPerDay);
            // The last three to the other.
            foreach (Pawn p in people.Skip(people.Count - 3)) DieOf(p, late);
            Run(game, PastTheWait);

            RunRecap recap = GodViewSnapshot.Capture().Recap!;
            Assert.Equal(RecapOutcome.Lost, recap.Outcome);
            Assert.Equal(lastToHeat ? RecapCause.Heat : RecapCause.Cold, recap.Cause);
            Assert.True(Find.Storyteller.deaths.DiedOf(early.defName) > Find.Storyteller.deaths.DiedOf(late.defName));
        }
    }
}
