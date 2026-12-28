using System.Collections.Generic;
using System.Linq;

using SimWorld.Defs;
using SimWorld.Economy;
using SimWorld.Factions;
using SimWorld.Sim;
using SimWorld.Tests.Content;

using Xunit;

namespace SimWorld.Tests.Economy
{
    /// <summary>
    /// A caravan sells only what its own people could carry. Seen in a run: an "orbital bulk goods trader" walked up as a
    /// caravan in the Bronze age carrying assault rifles. Orbital traders are reached by sending up to them, never on
    /// foot, and a caravan's stock keeps the tech ceiling its own raiders' arms keep
    /// (<see cref="FactionAdvancement.TechLevelOf"/>).
    /// </summary>
    public class CaravanStockCeilingTests : ContentTestBase
    {
        public CaravanStockCeilingTests(CoreContentFixture content) : base(content)
        {
            Find.FactionManager = new FactionManager();
        }

        private static ThingDef Knife => DefDatabase<ThingDef>.GetNamed("MeleeWeapon_Knife");

        private static ThingDef Revolver => DefDatabase<ThingDef>.GetNamed("Gun_Revolver");

        private static ThingDef Logs => DefDatabase<ThingDef>.GetNamed("WoodLog");

        private static TraderKindDef MixedKind() => new TraderKindDef
        {
            defName = "MixedAgesCaravan",
            label = "mixed caravan",
            stockGenerators = new List<StockGenerator>
            {
                new StockGenerator_MultiDef
                {
                    thingDefs = new List<ThingDefCountRange>
                    {
                        new ThingDefCountRange { def = Logs, count = new IntRange(5, 10) },
                        new ThingDefCountRange { def = Knife, count = new IntRange(1, 3) },
                        new ThingDefCountRange { def = Revolver, count = new IntRange(1, 3) },
                    },
                },
            },
        };

        [Fact]
        public void No_civilization_sends_an_orbital_trader_as_a_caravan()
        {
            foreach (FactionDef def in DefDatabase<FactionDef>.AllDefsListForReading)
            {
                if (def.caravanTraderKinds == null) continue;
                Assert.DoesNotContain(def.caravanTraderKinds, k => k.orbital);
            }
            // The kind itself is still defined, for when a way to reach traders aloft exists.
            Assert.True(DefDatabase<TraderKindDef>.GetNamed("Orbital_BulkGoods").orbital);
        }

        [Fact]
        public void Stock_above_the_ceiling_is_dropped_and_the_rest_kept_with_the_same_draws()
        {
            Assert.True(Revolver.techLevel > TechLevel.Neolithic);
            Assert.True(Knife.techLevel <= TechLevel.Neolithic);

            var uncappedRand = new RandomStream(3);
            var cappedRand = new RandomStream(3);
            List<(ThingDef def, int count)> uncapped = MixedKind().GenerateStock(uncappedRand);
            List<(ThingDef def, int count)> capped = MixedKind().GenerateStock(cappedRand, TechLevel.Neolithic);

            Assert.Contains(uncapped, s => s.def == Revolver);
            Assert.DoesNotContain(capped, s => s.def.techLevel > TechLevel.Neolithic);
            Assert.Equal(uncapped.Where(s => s.def.techLevel <= TechLevel.Neolithic), capped);
            Assert.Equal(uncappedRand.Range(0, 1_000_000), cappedRand.Range(0, 1_000_000));

            // No ceiling, or one the stock is under, drops nothing.
            Assert.Equal(uncapped, MixedKind().GenerateStock(new RandomStream(3), null));
            Assert.Equal(uncapped, MixedKind().GenerateStock(new RandomStream(3), Revolver.techLevel));
        }

        [Fact]
        public void A_stone_age_peoples_caravan_carries_no_guns()
        {
            var player = new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Ours", "F_Ours");
            var def = new FactionDef
            {
                defName = "StoneAgeTraders",
                label = "stone age traders",
                techLevel = TechLevel.Neolithic,
                caravanTraderKinds = new List<TraderKindDef> { MixedKind() },
            };
            var traders = new Faction(def, "Flint Folk", "F_Flint");
            Find.FactionManager.Add(player);
            Find.FactionManager.Add(traders);
            Assert.Equal(TechLevel.Neolithic, FactionAdvancement.TechLevelOf(traders));
            Rand.Current = new RandomStream(11);

            var incident = new global::SimWorld.Director.IncidentDef
            {
                defName = "TestStoneAgeCaravan",
                category = global::SimWorld.Director.IncidentCategoryDefOf.Misc,
                workerClass = typeof(global::SimWorld.Director.IncidentWorker_TraderCaravanArrival),
            };
            var worker = (global::SimWorld.Director.IncidentWorker_TraderCaravanArrival)incident.Worker;
            var parms = new global::SimWorld.Director.IncidentParms { target = new global::SimWorld.Director.CivilizationTarget() };

            Assert.True(worker.TryExecute(parms));
            Assert.Same(traders, worker.LastTraderFaction);
            List<(ThingDef def, int count)> goods = worker.LastTrader!.Goods.ToList();
            Assert.Contains(goods, g => g.def == Knife);
            Assert.DoesNotContain(goods, g => g.def.techLevel > FactionAdvancement.TechLevelOf(traders));
        }
    }
}
