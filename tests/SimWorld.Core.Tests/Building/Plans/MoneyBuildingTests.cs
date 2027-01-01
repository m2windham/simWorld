using System.Collections.Generic;
using System.Linq;

using SimWorld.Building;
using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.Director;
using SimWorld.Economy;
using SimWorld.Factions;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Tests.Quests;
using SimWorld.Things;
using SimWorld.World;

using Xunit;
using Xunit.Abstractions;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.Building
{
    /// <summary>
    /// The market and money families (buildings lane B5): a market holds a visiting caravan a little longer, and coin
    /// behind a strongroom's whole walls is out of a raider's or a night thief's reach until they break in.
    /// </summary>
    [Collection("GlobalDefs")]
    public class MoneyBuildingTests : ContentTestBase
    {
        private readonly ITestOutputHelper output;

        public MoneyBuildingTests(CoreContentFixture content, ITestOutputHelper output) : base(content)
        {
            this.output = output;
        }

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static BuildingPlanDef Plan(string name) => DefDatabase<BuildingPlanDef>.GetNamed(name);

        private static ThingDef Silver => EconomyThingDefOf.Silver;

        private static readonly (string Plan, string Family, int Priority, string Era, string Research, int MinPopulation)[] Forms =
        {
            ("Plan_MarketPlace", "Market", 40, "Bronze", "Currency", 20),
            ("Plan_MarketHall", "Market", 40, "Classical", "Markets", 40),
            ("Plan_CountingHouse", "Money", 45, "Medieval", "Banking", 40),
            ("Plan_Bank", "Money", 45, "Industrial", "Insurance", 40),
        };

        private static readonly IntVec3[] Sides = { new IntVec3(0, 0, 1), new IntVec3(0, 0, -1), new IntVec3(1, 0, 0), new IntVec3(-1, 0, 0) };

        // ---- content ----

        [Fact]
        public void Each_market_and_money_form_is_gated_by_its_research_in_its_own_age_and_climbs_its_family_in_order()
        {
            foreach ((string name, string family, int priority, string era, string research, int minPop) in Forms)
            {
                BuildingPlanDef p = Plan(name);
                Assert.Equal(family, p.family);
                Assert.Equal(priority, p.priority);
                Assert.Equal(era, p.era!.defName);
                ResearchProjectDef gate = Assert.Single(p.researchPrerequisites);
                Assert.Equal(research, gate.defName);
                Assert.True(gate.era == null || gate.era.order <= p.era.order, name + " waits on research from a later age");
                Assert.Equal(minPop, p.minPopulation);
                Assert.Empty(p.benches);
                Assert.Empty(p.ConfigErrors());
                Assert.Equal(family == "Market" ? typeof(PlanWantWorker_Traders) : typeof(PlanWantWorker_Coin), p.wantWorkerClass);
            }
            foreach (string family in new[] { "Market", "Money" })
            {
                List<BuildingPlanDef> climb = CivicWorksInitiative.Plans.Where(p => p.family == family).OrderBy(p => p.rung).ToList();
                Assert.Equal(Forms.Count(f => f.Family == family), climb.Count);
                for (int i = 1; i < climb.Count; i++)
                {
                    Assert.True(climb[i].rung > climb[i - 1].rung, family + ": two forms share a rung");
                    Assert.True(climb[i].era!.order >= climb[i - 1].era!.order, family + ": a later rung belongs to an earlier age");
                    Assert.True(climb[i].minPopulation >= climb[i - 1].minPopulation, family + ": a later rung needs fewer people");
                }
            }
        }

        [Fact]
        public void Markets_hold_stalls_and_a_wide_way_in_and_money_buildings_a_strongroom_behind_a_door_of_its_own()
        {
            foreach ((string name, string family, int _, string _, string _, int _) in Forms)
            {
                BuildingPlanDef p = Plan(name);
                var b = new PublicBuilding(p, new CellRect(0, 0, p.Size.x, p.Size.z), Rot4.North);
                Assert.True(p.Count(PlanPartKind.Stall) > 0, name + " has no stall or counter");
                foreach (IntVec3 c in b.Spots(PlanPartKind.Stall))
                {
                    Assert.True(b.InteriorContains(c), name + ": a stall at " + c + " is outside the walls");
                    Assert.True(Sides.Any(d => p.PartAt((c + d).x, (c + d).z) == PlanPartKind.Floor), name + ": the stall at " + c + " has no floor beside it");
                }
                if (family == "Market")
                {
                    Assert.False(Strongroom.HasStrongroom(p), name + " keeps a strongroom");
                    // A market lets a crowd in: a gate three doors wide, or doors in more than one place.
                    Assert.True(p.Count(PlanPartKind.Door) >= 2, name + " has one narrow door");
                    continue;
                }
                Assert.True(Strongroom.HasStrongroom(p), name + " has no strongroom");
                foreach (IntVec3 c in b.Spots(PlanPartKind.Strongroom)) Assert.True(b.InteriorContains(c));
                // The strongroom is its own room: every cell beside it is strongroom, wall or one door, never the
                // counting room's floor.
                var beside = new HashSet<PlanPartKind>();
                foreach (IntVec3 c in b.Spots(PlanPartKind.Strongroom))
                {
                    foreach (IntVec3 d in Sides) beside.Add(p.PartAt((c + d).x, (c + d).z));
                }
                Assert.Subset(new HashSet<PlanPartKind> { PlanPartKind.Strongroom, PlanPartKind.Wall, PlanPartKind.Door }, beside);
                Assert.Contains(PlanPartKind.Door, beside);
            }
            Assert.Equal(typeof(PlanFitOutWorker_OpenYard), Plan("Plan_MarketPlace").fitOutWorkerClass);
            Assert.Null(Plan("Plan_MarketHall").fitOutWorkerClass);
        }

        [Fact]
        public void A_market_place_is_kept_open_to_the_sky()
        {
            var map = new CoreMap(30, 30, TerrainDefOf.Soil);
            BuildingPlanDef p = Plan("Plan_MarketPlace");
            var b = new PublicBuilding(p, PublicBuilding.FootprintAt(new IntVec3(4, 0, 4), p.Size, Rot4.East), Rot4.East) { completedTick = 0 };
            IntVec3 inside = b.Spots(PlanPartKind.Stall).First();
            var outside = new IntVec3(1, 0, 1);
            map.roofGrid.SetRoof(inside, RoofDefOf.RoofConstructed);
            map.areaManager.BuildRoof[inside] = true;
            map.roofGrid.SetRoof(outside, RoofDefOf.RoofConstructed);

            Assert.Equal(0, p.FitOutWorker.FitOut(null!, map, b));
            foreach (IntVec3 c in b.footprint.Cells) Assert.True(map.areaManager.NoRoof[c]);
            Assert.Null(map.roofGrid.RoofAt(inside));
            Assert.False(map.areaManager.BuildRoof[inside]);
            // Nothing beyond the yard is touched.
            Assert.False(map.areaManager.NoRoof[outside]);
            Assert.NotNull(map.roofGrid.RoofAt(outside));
        }

        // ---- a town with a map ----

        /// <summary>A real town of <paramref name="people"/> with its map entered and a compound to hold public buildings.</summary>
        private static (ChoicePose Pose, CoreMap Map, SettlementCompound Compound) Town(int people, string seed = "b5")
        {
            ChoicePose pose = ChoicePose.New(seed);
            List<Pawn> living = pose.Home.Citizens.Where(p => !p.Dead).ToList();
            for (int i = people; i < living.Count; i++) pose.Home.RemoveCitizen(living[i], Departure.Left);
            while (pose.Home.Citizens.Count(p => !p.Dead) < people) pose.Home.AddCitizen(NewHuman("Townsman" + pose.Home.Citizens.Count));
            CoreMap map = pose.Home.InteriorMap ?? pose.Home.EnterMap(pose.World);
            SettlementCompound compound = ShelterKit.Compound(map);
            return (pose, map, compound);
        }

        /// <summary>A finished building of <paramref name="plan"/> recorded on the compound, its walls not raised.</summary>
        private static PublicBuilding Record(SettlementCompound compound, string plan, IntVec3 min)
        {
            BuildingPlanDef def = Plan(plan);
            var b = new PublicBuilding(def, PublicBuilding.FootprintAt(min, def.Size, Rot4.North), Rot4.North) { completedTick = 0 };
            compound.publicBuildings.Add(b);
            compound.EnsurePublicBuildingIds();
            return b;
        }

        /// <summary>Raises every wall and door of <paramref name="b"/>, the town's own, and marks it finished.</summary>
        private static void RaiseShell(CoreMap map, PublicBuilding b, Faction? owner)
        {
            foreach ((PlanPartKind kind, IntVec3 cell, Rot4 rot) in b.Shell)
            {
                (ThingDef def, ThingDef? stuff) = CivicWorksInitiative.PartDef(map, b, kind);
                foreach (Thing t in map.thingGrid.ThingsListAt(cell).ToList()) t.Destroy();
                Thing part = ThingMaker.MakeThing(def, def.MadeFromStuff ? stuff ?? GenStuff.DefaultStuffFor(def) : null);
                part.SetFaction(owner);
                GenSpawn.Spawn(part, cell, map, rot);
            }
            Assert.True(b.ShellStands(map));
            b.completedTick = Find.TickManager.TicksGame;
        }

        // ---- wanting one ----

        [Fact]
        public void A_town_wants_a_counting_house_once_it_holds_a_thousand_silver()
        {
            var map = new CoreMap(20, 20, TerrainDefOf.Soil);
            var town = new Settlement(WorldObjectDefOf.Settlement, 0, null, "Coinford", 0);
            BuildingPlanDef house = Plan("Plan_CountingHouse");
            Assert.False(house.WantWorker.Wants(town, map, house));
            town.SetStoreCount(Silver, Strongroom.CoinWorthGuarding - 1);
            Assert.False(house.WantWorker.Wants(town, map, house));
            // Gold is kept in a vault, but it is the silver purse that says the town handles money.
            town.SetStoreCount(Def("Gold"), 500);
            Assert.False(house.WantWorker.Wants(town, map, house));
            town.SetStoreCount(Silver, Strongroom.CoinWorthGuarding);
            Assert.True(house.WantWorker.Wants(town, map, house));
            Assert.True(Plan("Plan_Bank").WantWorker.Wants(town, map, Plan("Plan_Bank")));
        }

        [Fact]
        public void A_town_wants_a_market_once_a_caravan_has_come_or_it_is_a_market_town_and_a_market_holds_a_caravan_longer()
        {
            (ChoicePose pose, CoreMap map, SettlementCompound compound) = Town(20);
            Settlement home = pose.Home;
            BuildingPlanDef place = Plan("Plan_MarketPlace");
            Assert.Null(TraderArrival.At(home.tile));
            Assert.False(place.WantWorker.Wants(home, map, place));

            // The same roll with no market, a market place and a market hall: the stay grows with the market and
            // never past half as long again.
            TraderKindDef kind = DefDatabase<TraderKindDef>.AllDefsListForReading.First();
            int StayWith(string? plan)
            {
                TraderArrival.PruneDeparted();
                foreach (TraderCaravan old in pose.World.worldObjects.OfType<TraderCaravan>().ToList()) pose.World.worldObjects.Remove(old);
                compound.publicBuildings.RemoveAll(b => b.def.family == MarketBuildings.Family);
                if (plan != null) Record(compound, plan, new IntVec3(2, 0, 2));
                TraderCaravan caravan = TraderArrival.Land(home, kind, null, new[] { (Silver, 100) }, new RandomStream(9))!;
                Assert.NotNull(caravan);
                return caravan.DepartureTick - caravan.ArrivalTick;
            }
            int bare = StayWith(null);
            int withPlace = StayWith("Plan_MarketPlace");
            int withHall = StayWith("Plan_MarketHall");
            output.WriteLine("stay " + bare + " / " + withPlace + " / " + withHall);
            Assert.True(withPlace > bare);
            Assert.True(withHall > withPlace);
            Assert.True(withHall <= bare * MarketBuildings.MaxStayFactor + 1);

            // A caravan standing at the town is a caravan that has come: the market is wanted in a town of twenty.
            Assert.NotNull(TraderArrival.At(home.tile));
            Assert.True(place.WantWorker.Wants(home, map, place));

            // A market coming down, or one not yet finished, holds nobody.
            PublicBuilding hall = MarketBuildings.FinishedMarket(map)!;
            hall.beingDemolished = true;
            Assert.Equal(1f, MarketBuildings.StayFactor(home));
            hall.beingDemolished = false;
            hall.completedTick = SimWorld.Building.Building.UnknownBuiltTick;
            Assert.Equal(1f, MarketBuildings.StayFactor(home));

            // With no caravan, a market town of forty wants one all the same.
            foreach (TraderCaravan old in pose.World.worldObjects.OfType<TraderCaravan>().ToList()) pose.World.worldObjects.Remove(old);
            Assert.False(place.WantWorker.Wants(home, map, place));
            while (home.Citizens.Count(p => !p.Dead) < MarketBuildings.MarketTownSize) home.AddCitizen(NewHuman("Trader" + home.Citizens.Count));
            Assert.True(place.WantWorker.Wants(home, map, place));
        }

        // ---- the strongroom ----

        [Fact]
        public void A_raid_leaves_the_coin_in_a_whole_strongroom_and_takes_it_when_there_is_none_or_it_is_broken_into()
        {
            (ChoicePose pose, CoreMap map, SettlementCompound compound) = Town(20);
            Settlement home = pose.Home;
            ThingDef gold = Def("Gold");
            ThingDef meal = Def("MealSimple");
            void Fill()
            {
                home.SetStoreCount(Silver, 2000);
                home.SetStoreCount(gold, 100);
                home.SetStoreCount(meal, 1000);
            }

            // No strongroom: the band takes its share of everything worth carrying, coin included.
            Fill();
            Assert.True(SettlementRaidResolver.Loot(home, new RandomStream(5)) > 0);
            Assert.True(home.StoreCountOf(Silver) < 2000);
            Assert.True(home.StoreCountOf(gold) < 100);
            Assert.True(home.StoreCountOf(meal) < 1000);

            // A counting house raised and finished, walls whole: the coin stays, the grain and goods go as before.
            PublicBuilding vault = CivicWorksInitiative.TryPlan(map, compound, Plan("Plan_CountingHouse"))!;
            Assert.NotNull(vault);
            output.WriteLine("counting house at " + vault.footprint + " facing " + vault.rot);
            Faction? owner = home.faction;
            RaiseShell(map, vault, owner);
            Assert.Same(vault, Strongroom.Vault(map));
            Assert.True(Strongroom.Protects(home, Silver));
            Assert.True(Strongroom.Protects(home, gold));
            Assert.False(Strongroom.Protects(home, meal));
            Fill();
            Assert.True(SettlementRaidResolver.Loot(home, new RandomStream(5)) > 0);
            Assert.Equal(2000, home.StoreCountOf(Silver));
            Assert.Equal(100, home.StoreCountOf(gold));
            Assert.True(home.StoreCountOf(meal) < 1000);

            // Broken into: one wall of it down, and the coin is open to them until it is mended.
            IntVec3 breach = vault.Shell.First(p => p.Kind == PlanPartKind.Wall).Cell;
            map.thingGrid.ThingsListAt(breach).First(t => t.def == CivicWorksInitiative.PartDef(map, vault, PlanPartKind.Wall).Def).Destroy();
            Assert.False(vault.ShellStands(map));
            Assert.Null(Strongroom.Vault(map));
            Fill();
            SettlementRaidResolver.Loot(home, new RandomStream(5));
            Assert.True(home.StoreCountOf(Silver) < 2000);
            Assert.True(home.StoreCountOf(gold) < 100);

            // Mended, it keeps the coin again; a building not yet finished keeps nothing.
            RaiseShell(map, vault, owner);
            Assert.True(Strongroom.Protects(home, Silver));
            vault.completedTick = SimWorld.Building.Building.UnknownBuiltTick;
            Assert.False(Strongroom.Protects(home, Silver));
        }

        [Fact]
        public void Night_thieves_take_food_but_not_the_coin_in_a_whole_strongroom()
        {
            (ChoicePose pose, CoreMap map, SettlementCompound compound) = Town(8);
            Settlement home = pose.Home;
            Assert.True(OutlawNightTheft.StealsAtNight(home));
            ThingDef meal = Def("MealSimple");

            // No strongroom: the thieves take their silver.
            home.SetStoreCount(Silver, 500);
            home.SetStoreCount(meal, 600);
            OutlawNightTheft.Theft open = OutlawNightTheft.Steal(home, 3, null);
            Assert.True(open.Silver > 0);
            Assert.Equal(500 - open.Silver, home.StoreCountOf(Silver));

            // A bank with its walls whole: food goes, the coin stays, and the letter names no silver.
            PublicBuilding bank = CivicWorksInitiative.TryPlan(map, compound, Plan("Plan_Bank"))!;
            Assert.NotNull(bank);
            RaiseShell(map, bank, home.faction);
            home.SetStoreCount(Silver, 500);
            home.SetStoreCount(meal, 600);
            OutlawNightTheft.Theft kept = OutlawNightTheft.Steal(home, 3, null);
            Assert.Equal(0, kept.Silver);
            Assert.Equal(500, home.StoreCountOf(Silver));
            Assert.True(kept.Nutrition > 0f);
            Assert.True(home.StoreCountOf(meal) < 600);
            Assert.DoesNotContain("silver", OutlawNightTheft.Lost(kept));

            // Its door broken: the coin is theirs again.
            IntVec3 door = bank.Shell.First(p => p.Kind == PlanPartKind.Door).Cell;
            map.thingGrid.ThingsListAt(door).First(t => t.def == CivicWorksInitiative.PartDef(map, bank, PlanPartKind.Door).Def).Destroy();
            OutlawNightTheft.Theft broken = OutlawNightTheft.Steal(home, 3, null);
            Assert.True(broken.Silver > 0);
        }

        [Fact]
        public void Every_market_and_money_form_finds_ground_in_a_real_town()
        {
            (ChoicePose _, CoreMap map, SettlementCompound compound) = Town(20);
            foreach ((string name, string _, int _, string _, string _, int _) in Forms)
            {
                PublicBuilding? sited = CivicWorksInitiative.TryPlan(map, compound, Plan(name));
                output.WriteLine(name + " " + (sited == null ? "no site" : sited.footprint + " facing " + sited.rot));
                Assert.NotNull(sited);
            }
        }
    }
}
