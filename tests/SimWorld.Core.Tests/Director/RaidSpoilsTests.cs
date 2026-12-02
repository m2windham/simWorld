using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Economy;
using SimWorld.Factions;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.World;

using Xunit;

namespace SimWorld.Tests.Director
{
    /// <summary>
    /// What a raid is sized from and what it takes (<see cref="RaidSpoils"/>): the goods a band of raiders would
    /// carry home, not the woodpile. Seed 2025 on Dec 1 held 62k logs, about 74k of its 91k wealth, and drew
    /// raids twice its neighbours' size for timber nobody would haul away.
    /// </summary>
    [Collection("GlobalDefs")]
    public class RaidSpoilsTests : ContentTestBase
    {
        public RaidSpoilsTests(CoreContentFixture content) : base(content)
        {
            Find.FactionManager = new FactionManager();
            NameUseChecker.Clear();
        }

        private static ThingDef Def(string defName) => DefDatabase<ThingDef>.GetNamed(defName);

        private static Settlement Town(string name, int tile, int citizens = 0)
        {
            var settlement = new Settlement(WorldObjectDefOf.Settlement, tile, null, name, 0);
            for (int i = 0; i < citizens; i++) settlement.AddCitizen(NewHuman(name + i));
            return settlement;
        }

        [Fact]
        public void Raiders_carry_off_food_metal_cloth_and_coin_and_leave_timber_stone_ore_and_coal()
        {
            Assert.NotNull(RaidSpoilsDefOf.RaidSpoils);

            foreach (string treasure in new[] { "Silver", "Steel", "RawRice", "Cloth" })
            {
                Assert.True(RaidSpoils.WorthCarryingOff(Def(treasure)), treasure + " should be worth carrying off");
            }
            foreach (string bulk in new[] { "WoodLog", "Coal", "IronOre", "BlocksGranite", "BlocksLimestone", "BlocksSandstone" })
            {
                Assert.False(RaidSpoils.WorthCarryingOff(Def(bulk)), bulk + " is too heavy to carry off");
            }
        }

        [Fact]
        public void A_huge_woodpile_does_not_make_a_town_worth_raiding()
        {
            Settlement town = Town("Timber", 1);
            var target = new CivilizationTarget();
            target.SetSettlements(new[] { town });

            town.AddStore(Def("WoodLog"), 60000);
            town.AddStore(Def("BlocksGranite"), 2000);
            Assert.Equal(0f, target.PlayerWealthForStoryteller);

            ThingDef silver = Def("Silver");
            town.AddStore(silver, 500);
            Assert.Equal(TradeUtility.BaseMarketValue(silver) * 500f, target.PlayerWealthForStoryteller, 3);
        }

        [Fact]
        public void A_raid_that_overruns_a_town_takes_its_goods_and_leaves_its_woodpile()
        {
            // Nobody to defend it, so the raid wins every time and loots.
            Settlement town = Town("Undefended", 7);
            town.AddStore(Def("WoodLog"), 1000);
            town.AddStore(Def("BlocksGranite"), 300);
            town.AddStore(Def("Steel"), 100);
            var target = new CivilizationTarget();
            target.SetSettlements(new[] { town });

            var faction = new Faction(DefDatabase<FactionDef>.GetNamed("RoughOutlanders"), "Rough", "F_Rough");
            var worker = (IncidentWorker_RaidEnemy)IncidentDefOf.RaidEnemy.Worker;
            Assert.True(worker.TryExecute(new IncidentParms { target = target, points = 500f, faction = faction }));

            Assert.NotNull(worker.LastRaidOutcome);
            Assert.False(worker.LastRaidOutcome!.Value.Repelled);
            Assert.True(town.StoreCountOf(Def("Steel")) < 100, "the steel was the point of the raid");
            Assert.Equal(1000, town.StoreCountOf(Def("WoodLog")));
            Assert.Equal(300, town.StoreCountOf(Def("BlocksGranite")));
        }
    }
}
