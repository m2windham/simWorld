using System;
using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Economy;
using SimWorld.Factions;
using SimWorld.God.View;
using SimWorld.Letters;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.World;

using Xunit;

using CoreWorld = SimWorld.World.World;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// A declared war brings war parties (<see cref="WarCampaign"/>, tension C4). Before, a war with a town drew raids
    /// only through the storyteller's ordinary lottery, where a war foe was one thin ticket among the reaver bands,
    /// and goodwill drifting back past hostile made it no ticket at all. Real wars of the ages before the railway were
    /// fought in campaigning seasons: an army mustered and marched once a year, openly. And when the enemy cannot
    /// reach us, the town is told so rather than left waiting for an attack that cannot come.
    /// </summary>
    [Collection("GlobalDefs")]
    public class WarCampaignTests : ContentTestBase
    {
        public WarCampaignTests(CoreContentFixture content) : base(content)
        {
        }

        private sealed class Pose
        {
            public CoreWorld World = null!;
            public Faction Player = null!;
            public Settlement Home = null!;
        }

        private static Pose NewWorld(string seed)
        {
            Game game = Game.NewGame(SimWorld.Scenario.ScenarioDefOf.TribalStart.scenario, seed, subdivisionOverride: 3, soloStart: false,
                startTile: global::SimWorld.Tests.Content.WrittenOnSite.OfPopulated(seed), bandSize: 20);
            Faction player = Find.FactionManager.OfPlayer!;
            foreach (Faction f in Find.FactionManager.AllFactionsListForReading)
            {
                if (!ReferenceEquals(f, player)) f.defeated = true;
            }
            return new Pose { World = game.World!, Player = player, Home = game.CivilizationTarget.Seat! };
        }

        private static Faction Enemy(Pose pose, string def, string name, int tile)
        {
            var faction = new Faction(DefDatabase<FactionDef>.GetNamed(def), name, "F_" + name);
            Find.FactionManager.Add(faction);
            var camp = new Settlement(WorldObjectDefOf.Settlement, tile, faction, name + " seat", 0);
            camp.AddStatisticalPeople(60);
            pose.World.worldObjects.Add(camp);
            return faction;
        }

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

        private static int AcrossOpenSea(CoreWorld world, int from)
        {
            WorldGrid grid = world.grid;
            for (int b = 0; b < grid.TilesCount; b++)
            {
                if (grid.Tiles[b].WaterCovered) continue;
                if (!SeaLanes.TryRoute(grid, from, b, SeaReach.Coastal, out _) && SeaLanes.TryRoute(grid, from, b, SeaReach.Open, out _)) return b;
            }
            throw new InvalidOperationException("this seed's world has no open-sea strait from the home tile");
        }

        private static RaidAftermath Aftermath => Find.Storyteller.raidAftermath;

        private static void CampaignAt(int tick)
        {
            Find.TickManager.DebugSetTicksGame(tick);
            Aftermath.Campaign.CampaignTick(tick, Aftermath.Forewarning, Aftermath);
        }

        private static int Day(float day) => (int)(day * GenDate.TicksPerDay);

        [Fact]
        public void An_enemy_at_war_marches_on_us_once_a_season_and_is_seen_coming()
        {
            Pose pose = NewWorld("1");
            Faction tribe = Enemy(pose, "TribalCivilization", "Tribe", NearestCoastalNeighbour(pose.World, pose.Home.tile));
            Assert.True(RaidReach.Reaches(tribe, pose.Home));
            Assert.Equal(GodCommandOutcome.Done, GodCommands.OpenSettlement(pose.Home.tile).Outcome);
            int start = Day(10);
            Find.TickManager.DebugSetTicksGame(start);
            Assert.True(pose.Player.DeclareWar(tribe));

            int sentAt = -1;
            for (int t = start; t < start + GenDate.TicksPerYear && sentAt < 0; t += Storyteller.IncidentCycleLengthTicks)
            {
                CampaignAt(t);
                if (Aftermath.Campaign.CampaignsSent > 0) sentAt = t;
            }

            Assert.True(sentAt >= 0, "a year at war brought no campaign");
            Assert.True(sentAt - start >= WarCampaign.MusterTicks, "an army needs time to muster");
            PendingWarParty party = Assert.Single(Aftermath.Forewarning.Pending);
            Assert.Same(tribe, party.faction);
            Assert.True(party.campaign);
            Letter warning = Assert.Single(Find.LetterStack.LettersListForReading, l => l.label.StartsWith("War party sighted", StringComparison.Ordinal));
            Assert.Contains("on campaign", warning.text, StringComparison.Ordinal);
            Assert.Contains("Peace with Tribe", warning.text, StringComparison.Ordinal);

            // No second campaign while the first is on the road, nor within the season.
            for (int t = sentAt + Storyteller.IncidentCycleLengthTicks; t < party.arriveTick; t += Storyteller.IncidentCycleLengthTicks) CampaignAt(t);
            Assert.Equal(1, Aftermath.Campaign.CampaignsSent);

            // It arrives as the band that was seen.
            Find.TickManager.DebugSetTicksGame(party.arriveTick);
            Find.Storyteller.incidentQueue.IncidentQueueTick();
            Assert.Empty(Aftermath.Forewarning.Pending);
            Letter arrival = Assert.Single(Find.LetterStack.LettersListForReading, l => l.label.StartsWith("Raid:", StringComparison.Ordinal));
            Assert.Contains("seen coming", arrival.text, StringComparison.Ordinal);
            RaidAccount account = Assert.Single(Aftermath.Accounts.Open);
            Assert.True(account.forewarned);
            Assert.Same(tribe, account.faction);
        }

        [Fact]
        public void A_war_with_a_people_who_cannot_reach_us_is_told_once()
        {
            Pose pose = NewWorld("1");
            Faction tribe = Enemy(pose, "TribalCivilization", "Tribe", AcrossOpenSea(pose.World, pose.Home.tile));
            Find.TickManager.DebugSetTicksGame(Day(10));
            Assert.True(pose.Player.DeclareWar(tribe));

            for (int t = Day(10); t < Day(10) + GenDate.TicksPerYear; t += Storyteller.IncidentCycleLengthTicks) CampaignAt(t);

            Letter told = Assert.Single(Find.LetterStack.LettersListForReading, l => l.label.StartsWith("War with", StringComparison.Ordinal));
            Assert.Equal("War with Tribe: out of reach", told.label);
            Assert.Contains("cannot reach us", told.text, StringComparison.Ordinal);
            Assert.Equal(0, Aftermath.Campaign.CampaignsSent);
            Assert.Empty(Aftermath.Forewarning.Pending);
        }

        [Fact]
        public void A_band_that_was_always_our_enemy_raids_as_it_always_did_and_opens_no_war_front()
        {
            Pose pose = NewWorld("1");
            Faction reavers = Enemy(pose, "RoughOutlanders", "Reavers", NearestCoastalNeighbour(pose.World, pose.Home.tile));
            Assert.True(reavers.IsPermanentEnemy);
            pose.Player.SetRelationDirect(reavers, FactionRelationKind.Hostile, -100);

            for (int t = Day(10); t < Day(40); t += Storyteller.IncidentCycleLengthTicks) CampaignAt(t);

            Assert.Empty(Aftermath.Campaign.Fronts);
            Assert.Equal(0, Aftermath.Campaign.CampaignsSent);
        }

        [Fact]
        public void A_war_front_survives_a_save()
        {
            Pose pose = NewWorld("1");
            Faction tribe = Enemy(pose, "TribalCivilization", "Tribe", AcrossOpenSea(pose.World, pose.Home.tile));
            Find.TickManager.DebugSetTicksGame(Day(10));
            Assert.True(pose.Player.DeclareWar(tribe));
            CampaignAt(Day(10));
            WarFront front = Assert.Single(Aftermath.Campaign.Fronts);

            string xml = Scribe.SaveToString(new SaveRoot { factions = Find.FactionManager.AllFactionsListForReading.ToList(), campaign = Aftermath.Campaign }, "root");
            SaveRoot loaded = Scribe.Load<SaveRoot>(xml, "root", out IReadOnlyList<string> errors);

            Assert.Empty(errors);
            WarFront back = Assert.Single(loaded.campaign!.Fronts);
            Assert.Equal("Tribe", back.faction!.name);
            Assert.Equal(front.warSeenTick, back.warSeenTick);
            Assert.Equal(front.lastCampaignTick, back.lastCampaignTick);
            Assert.True(back.toldOutOfReach);
            Assert.Equal(front.campaigns, back.campaigns);
        }

        private sealed class SaveRoot : IExposable
        {
            public List<Faction> factions = new List<Faction>();
            public WarCampaign? campaign;

            public void ExposeData()
            {
                List<Faction>? f = factions;
                Scribe_Collections.Look(ref f, "factions", LookMode.Deep);
                factions = f ?? new List<Faction>();
                Scribe_Deep.Look(ref campaign, "campaign");
            }
        }
    }
}
