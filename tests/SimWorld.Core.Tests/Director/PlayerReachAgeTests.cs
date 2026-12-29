using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Factions;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Tests.Factions;
using SimWorld.Economy;

using Xunit;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// The player's own war parties (a punitive strike, an answer to an ally's call) reach as far as its age lets
    /// them, as a rival's of the same age do. Its def says Industrial, RimWorld's colony value, and reach used to be
    /// reckoned by that: a stone-age band could march a strike any distance and over open sea.
    /// </summary>
    [Collection("GlobalDefs")]
    public class PlayerReachAgeTests : ContentTestBase
    {
        public PlayerReachAgeTests(CoreContentFixture content) : base(content)
        {
            Find.FactionManager = new FactionManager();
            Find.ResearchManager = new ResearchManager();
        }

        private static Faction Player() =>
            new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Ours", "F_Ours");

        private static Faction Tribe() =>
            new Faction(DefDatabase<FactionDef>.GetNamed("TribalCivilization"), "Theirs", "F_Theirs");

        [Fact]
        public void A_stone_age_civilization_walks_a_war_party_days_not_the_world_and_keeps_to_the_coast()
        {
            Faction ours = Player();
            Assert.True(ours.def.techLevel >= TechLevel.Industrial, "the premise: the player's def is Industrial");

            float days = RaidReach.MaxTravelDays(ours);
            Assert.False(float.IsPositiveInfinity(days), "a stone-age band marched a strike any distance");
            Assert.Equal(SeaReach.Coastal, RaidReach.SeaReachOf(ours));
            // As far as a neighbour of the same age, no farther.
            WorldAge.In("Agrarian");
            Assert.Equal(RaidReach.MaxTravelDays(Tribe()), days);
        }

        [Fact]
        public void The_civilizations_reach_grows_with_its_own_age()
        {
            Faction ours = Player();
            float stone = RaidReach.MaxTravelDays(ours);

            WorldAge.In("Classical");
            float classical = RaidReach.MaxTravelDays(ours);
            Assert.True(classical > stone, "reach did not grow from the stone age to the classical: " + stone + " -> " + classical);
            Assert.Equal(SeaReach.Coastal, RaidReach.SeaReachOf(ours));

            WorldAge.In("Industrial");
            Assert.True(float.IsPositiveInfinity(RaidReach.MaxTravelDays(ours)), "rail and steam carry war anywhere");
            Assert.Equal(SeaReach.Open, RaidReach.SeaReachOf(ours));
        }
    }
}
