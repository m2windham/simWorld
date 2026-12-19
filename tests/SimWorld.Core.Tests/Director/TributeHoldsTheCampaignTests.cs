using System;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Economy;
using SimWorld.Factions;
using SimWorld.God.View;
using SimWorld.Quests;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.World;

using Xunit;

using CoreWorld = SimWorld.World.World;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// A people at war whose tribute demand waits on the town's answer, or was agreed and is not yet handed over, sends
    /// no campaign (round 5 blind review, chaotic seed 99: tribute accepted on day 21, an army on campaign sighted on day
    /// 22, two dead on day 23).
    /// </summary>
    [Collection("GlobalDefs")]
    public class TributeHoldsTheCampaignTests : ContentTestBase
    {
        public TributeHoldsTheCampaignTests(CoreContentFixture content) : base(content)
        {
        }

        private static RaidAftermath Aftermath => Find.Storyteller.raidAftermath;

        private static int NearestCoastalNeighbour(CoreWorld world, int from)
        {
            WorldGrid grid = world.grid;
            int best = -1;
            float bestCost = float.MaxValue;
            for (int b = 0; b < grid.TilesCount; b++)
            {
                if (b == from || grid.Tiles[b].WaterCovered) continue;
                if (SeaLanes.TryRoute(grid, from, b, SeaReach.Coastal, out float cost) && cost < bestCost && cost > 0f)
                {
                    best = b;
                    bestCost = cost;
                }
            }
            Assert.True(best >= 0, "no land neighbour");
            return best;
        }

        private static int RunYear(int start)
        {
            for (int t = start; t < start + GenDate.TicksPerYear; t += Storyteller.IncidentCycleLengthTicks)
            {
                Find.TickManager.DebugSetTicksGame(t);
                Aftermath.Campaign.CampaignTick(t, Aftermath.Forewarning, Aftermath);
                if (Aftermath.Campaign.CampaignsSent > 0) return t;
            }
            return -1;
        }

        [Fact]
        public void A_people_whose_tribute_waits_sends_no_campaign_and_marches_once_it_is_settled()
        {
            Game game = Game.NewGame(SimWorld.Scenario.ScenarioDefOf.TribalStart.scenario, "1", subdivisionOverride: 3, soloStart: false,
                startTile: WrittenOnSite.OfPopulated("1"), bandSize: 20);
            Faction player = Find.FactionManager.OfPlayer!;
            foreach (Faction f in Find.FactionManager.AllFactionsListForReading)
            {
                if (!ReferenceEquals(f, player)) f.defeated = true;
            }
            CoreWorld world = game.World!;
            Settlement home = game.CivilizationTarget.Seat!;
            var tribe = new Faction(DefDatabase<FactionDef>.GetNamed("TribalCivilization"), "Tribe", "F_Tribe");
            Find.FactionManager.Add(tribe);
            var camp = new Settlement(WorldObjectDefOf.Settlement, NearestCoastalNeighbour(world, home.tile), tribe, "Tribe seat", 0);
            camp.AddStatisticalPeople(60);
            world.worldObjects.Add(camp);
            Assert.Equal(GodCommandOutcome.Done, GodCommands.OpenSettlement(home.tile).Outcome);
            int start = (int)(10f * GenDate.TicksPerDay);
            Find.TickManager.DebugSetTicksGame(start);
            Assert.True(player.DeclareWar(tribe));

            var quest = new Quest { id = 9401, initiateSignal = "quest9401.initiate" };
            quest.AddPart(new QuestPart_Tribute
            {
                inSignal = quest.initiateSignal,
                silverDemanded = 200f,
                factionLoadId = tribe.loadID,
            });
            Find.QuestManager.Add(quest);
            Assert.True(BandTribute.AwaitingAnswer(tribe));

            Assert.Equal(-1, RunYear(start));
            Assert.Equal(0, Aftermath.Campaign.CampaignsSent);

            Find.QuestManager.Remove(quest);
            Assert.False(BandTribute.AwaitingAnswer(tribe));
            Assert.True(RunYear(start + GenDate.TicksPerYear) >= 0, "with the demand settled the war goes on");
        }
    }
}
