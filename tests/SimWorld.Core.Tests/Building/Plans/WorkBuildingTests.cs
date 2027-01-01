using System.Collections.Generic;
using System.Linq;

using SimWorld.Building;
using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.God.View;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Research;
using SimWorld.Scenario;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.World;

using Xunit;
using Xunit.Abstractions;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.Building
{
    /// <summary>
    /// The work buildings (buildings lane B3): the forge family's ironworks, and the workshop family (craft workshop,
    /// guild craft workshop, factory), fitted only with the benches the town has a use for.
    /// </summary>
    [Collection("GlobalDefs")]
    public class WorkBuildingTests : ContentTestBase
    {
        private readonly ITestOutputHelper output;

        public WorkBuildingTests(CoreContentFixture content, ITestOutputHelper output) : base(content)
        {
            this.output = output;
            NameUseChecker.Clear();
        }

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static BuildingPlanDef Plan(string name) => DefDatabase<BuildingPlanDef>.GetNamed(name);

        // ---- content ----

        [Fact]
        public void The_workshop_family_climbs_from_craft_workshop_to_factory_with_the_crafts_it_houses()
        {
            string[] names = { "Plan_CraftWorkshop", "Plan_GuildCraftWorkshop", "Plan_Factory" };
            string[] research = { "Masonry", "GuildSystem", "IndustrialCapitalism" };
            string[] eras = { "Bronze", "Medieval", "Industrial" };
            int[] sizes = { 20, 40, 80 };
            int lastBenches = 0;
            for (int i = 0; i < names.Length; i++)
            {
                BuildingPlanDef p = Plan(names[i]);
                Assert.Empty(p.ConfigErrors());
                Assert.Equal("Workshop", p.family);
                Assert.Equal(i + 1, p.rung);
                Assert.Equal(25, p.priority);
                Assert.Equal(eras[i], p.era!.defName);
                Assert.Equal(sizes[i], p.minPopulation);
                Assert.Equal(new[] { research[i] }, p.researchPrerequisites.Select(r => r.defName));
                Assert.Equal(new[] { "TableStonecutter", "TableTailor" }, p.benches.Select(b => b.defName).Distinct().OrderBy(n => n));
                Assert.IsType<PlanWantWorker_Crafts>(p.WantWorker);
                Assert.IsType<PlanFitOutWorker_Crafts>(p.FitOutWorker);
                Assert.True(p.benches.Count >= lastBenches, names[i] + " holds fewer benches than the form before it");
                lastBenches = p.benches.Count;
                var b = new PublicBuilding(p, new CellRect(0, 0, p.Size.x, p.Size.z), Rot4.North);
                Assert.All(b.BenchSpots, s => Assert.True(b.InteriorContains(s.Cell)));
            }
        }

        [Fact]
        public void The_ironworks_is_the_forges_third_form_holding_the_forges_and_the_towns_own_furnaces()
        {
            BuildingPlanDef works = Plan("Plan_Ironworks");
            Assert.Empty(works.ConfigErrors());
            Assert.Equal("Forge", works.family);
            Assert.Equal(3, works.rung);
            Assert.Equal("Industrial", works.era!.defName);
            Assert.Equal(new[] { "CokeSmelting" }, works.researchPrerequisites.Select(r => r.defName));
            Assert.True(works.minPopulation >= Plan("Plan_GuildWorkshop").minPopulation);
            Assert.Equal(2, works.benches.Count(b => b.defName == "Smithy"));
            Assert.Contains(works.benches, b => b.defName == "Bloomery");
            Assert.Contains(works.benches, b => b.defName == "SmeltingFurnace");
            // Power is rare in a town here, so the works never asks for the electric smelter.
            Assert.DoesNotContain(works.benches, b => b.defName == "ElectricSmelter");
            Assert.IsType<PlanWantWorker_Works>(works.WantWorker);
            Assert.IsType<PlanFitOutWorker_Works>(works.FitOutWorker);
            Assert.True(WorkBuildings.IsFurnace(Def("Bloomery")));
            Assert.True(WorkBuildings.IsFurnace(Def("SmeltingFurnace")));
            Assert.False(WorkBuildings.IsFurnace(Def("Smithy")));
        }

        [Fact]
        public void No_mill_is_planned_while_the_food_chain_has_no_grain_to_grind()
        {
            // Meals cook straight from raw crops (Recipes_Food.xml): there is no flour for a mill to make. Parked.
            Assert.DoesNotContain(CivicWorksInitiative.Plans, p => p.family == "Mill");
        }

        [Fact]
        public void A_journeymans_bench_waits_for_days_of_work_not_an_afternoons()
        {
            float day = WorkBuildingTuning.BenchWorkPerDay;
            RecipeDef robe = Def("TableTailor").AllRecipes.First(r => r.workAmount > 0);
            // A whole town's robes at once is hours of one bench's work, not days.
            Assert.True(40 * robe.workAmount < WorkBuildingTuning.JourneymanBacklogDays * day);
            Assert.True(WorkBuildingTuning.JourneymanBacklogDays >= 1f);
        }

        // ---- a town ----

        private sealed class Town
        {
            public Game Game = null!;
            public Settlement Settlement = null!;
            public CoreMap Map => Settlement.InteriorMap!;
            public Faction Faction = null!;
        }

        private Town Founded(string seed, string era, params string[] learned)
        {
            CoreMap.ResetMapIdCounter();
            var t = new Town
            {
                Game = Game.NewGame(DefDatabase<ScenarioDef>.GetNamed("TribalStart").scenario, seed, subdivisionOverride: 3, soloStart: true, bandSize: 24,
                    startTile: WrittenOnSite.Of(seed)),
            };
            t.Settlement = t.Game.World!.worldObjects.OfType<Settlement>().First();
            Assert.Equal(GodCommandOutcome.Done, GodCommands.OpenSettlement(t.Settlement.tile).Outcome);
            t.Faction = t.Settlement.Citizens.First(p => p.Spawned).Faction!;
            for (int i = 0; i < 2000 && t.Map.settlementCompound == null; i++) t.Game.TickManager.DoSingleTick();
            Assert.NotNull(t.Map.settlementCompound);
            ResearchManager research = Find.ResearchManager;
            int order = DefDatabase<EraDef>.GetNamed(era).order;
            foreach (EraDef e in DefDatabase<EraDef>.AllDefsListForReading.Where(e => e.order < order))
            {
                foreach (ResearchProjectDef p in e.Projects) research.SetProjectFinishedForSetup(p);
            }
            foreach (string p in learned) research.SetProjectFinishedForSetup(DefDatabase<ResearchProjectDef>.GetNamed(p));
            t.Settlement.AddStore(Def("MealSimple"), 2000);
            t.Settlement.AddStore(Def("BlocksGranite"), 1000);
            return t;
        }

        private static void Clear(Town t, params string[] defs)
        {
            foreach (string d in defs)
            {
                foreach (Thing s in t.Map.listerThings.ThingsOfDef(Def(d)).ToList()) s.Destroy();
            }
        }

        private static bool Free(CoreMap map, IntVec3 c, ThingDef def, IntVec3 band) =>
            c.x > 3 && c.z > 3 && c.x < map.Size.x - 4 && c.z < map.Size.z - 4
            && DwellingUtility.DwellingAt(map, c) == null && GenConstruct.CanPlaceBlueprintAt(def, c, map, out _)
            && SettlementReach.CanReach(map, band, c);

        /// <summary>A finished bench of the town's own near its band, on a cell no public building covers.</summary>
        private static ThingWithComps OwnBench(Town t, string defName)
        {
            CoreMap map = t.Map;
            IntVec3 band = SettlementReach.BandCell(map)!.Value;
            ThingDef def = Def(defName);
            IntVec3 cell = map.AllCells
                .Where(c => Free(map, c, def, band) && !CivicWorksInitiative.On(map).Any(b => b.footprint.ExpandedBy(1).Contains(c)))
                .OrderBy(c => (c - band).LengthHorizontalSquared).ThenBy(c => c.x).ThenBy(c => c.z).First();
            return Spawn(t, def, cell, Rot4.North);
        }

        private static ThingWithComps Spawn(Town t, ThingDef def, IntVec3 cell, Rot4 rot)
        {
            var bench = (ThingWithComps)ThingMaker.MakeThing(def, def.MadeFromStuff ? Def("WoodLog") : null);
            bench.SetFaction(t.Faction);
            GenSpawn.Spawn(bench, cell, t.Map, rot);
            return bench;
        }

        /// <summary>A building of <paramref name="plan"/> planned on the map with its walls and door already standing.</summary>
        private static PublicBuilding Standing(Town t, string plan)
        {
            CoreMap map = t.Map;
            PublicBuilding? b = CivicWorksInitiative.TryPlan(map, map.settlementCompound!, Plan(plan));
            Assert.NotNull(b);
            foreach ((PlanPartKind kind, IntVec3 cell, Rot4 rot) in b!.Shell)
            {
                (ThingDef def, ThingDef? stuff) = CivicWorksInitiative.PartDef(map, b, kind);
                Thing part = ThingMaker.MakeThing(def, def.MadeFromStuff ? stuff ?? GenStuff.DefaultStuffFor(def) : null);
                part.SetFaction(t.Faction);
                GenSpawn.Spawn(part, cell, map, rot);
            }
            Assert.True(b.ShellStands(map));
            b.completedTick = Find.TickManager.TicksGame;
            return b;
        }

        private static IEnumerable<(ThingDef Bench, IntVec3 Cell, int Nth)> Spots(PublicBuilding b)
        {
            var seen = new Dictionary<ThingDef, int>();
            foreach ((ThingDef bench, IntVec3 cell) in b.BenchSpots)
            {
                int nth = seen.TryGetValue(bench, out int n) ? n : 0;
                seen[bench] = nth + 1;
                yield return (bench, cell, nth);
            }
        }

        private static bool Planned(CoreMap map, IntVec3 cell, ThingDef bench) =>
            map.thingGrid.ThingsListAt(cell).Any(x => ReferenceEquals(x.def, bench) || ReferenceEquals(x.def.entityToBuild, bench));

        // ---- want workers ----

        [Fact]
        public void A_town_wants_a_craft_workshop_once_half_its_crafts_stand_and_not_before()
        {
            Town t = Founded("work-want", "Classical");
            CoreMap map = t.Map;
            BuildingPlanDef shop = Plan("Plan_CraftWorkshop");
            Clear(t, "TableTailor", "TableStonecutter");
            Assert.False(shop.WantWorker.Wants(t.Settlement, map, shop), "wanted with no craft working");

            OwnBench(t, "TableTailor");
            Assert.True(shop.WantWorker.Wants(t.Settlement, map, shop), "a town that tailors in the yard should want the workshop");

            // Crafts are counted, not benches: the guild shop lists two benches of each, and one craft of two is half.
            BuildingPlanDef guild = Plan("Plan_GuildCraftWorkshop");
            Assert.True(guild.WantWorker.Wants(t.Settlement, map, guild), "a journeyman's spot raised the bar");
        }

        [Fact]
        public void A_town_wants_the_ironworks_once_its_forge_stands_furnace_or_none()
        {
            Town t = Founded("work-wantworks", "Industrial", "CokeSmelting");
            CoreMap map = t.Map;
            BuildingPlanDef works = Plan("Plan_Ironworks");
            Clear(t, "Smithy", "Bloomery", "SmeltingFurnace");
            Assert.False(works.WantWorker.Wants(t.Settlement, map, works));
            OwnBench(t, "Smithy");
            Assert.True(works.WantWorker.Wants(t.Settlement, map, works));
        }

        // ---- which spots a building fills ----

        [Fact]
        public void A_workshop_takes_in_the_towns_bench_and_adds_a_journeymans_only_when_orders_outrun_it()
        {
            Town t = Founded("work-journeyman", "Medieval", "GuildSystem");
            CoreMap map = t.Map;
            Clear(t, "TableTailor");
            ThingWithComps tailor = OwnBench(t, "TableTailor");
            PublicBuilding guild = Standing(t, "Plan_GuildCraftWorkshop");
            PlanFitOutWorker fit = guild.def.FitOutWorker;
            ThingDef tailorDef = Def("TableTailor");

            Assert.True(fit.HoldsBench(t.Settlement, map, guild, tailorDef, 0), "the town's own tailor's bench is not taken in");
            Assert.False(fit.HoldsBench(t.Settlement, map, guild, tailorDef, 1), "a journeyman's bench with no work waiting");
            Assert.False(fit.HoldsBench(t.Settlement, map, guild, tailorDef, 2));

            // A short order is still one bench's work.
            RecipeDef robe = tailorDef.AllRecipes.First(r => r.workAmount > 0);
            BillStack stack = tailor.GetComp<CompBillGiver>()!.BillStack;
            foreach (Bill b in stack.Bills.ToList()) stack.Delete(b);
            stack.AddBill(new Bill_Production(robe) { repeatMode = BillRepeatMode.RepeatCount, repeatCount = 10 });
            Assert.False(fit.HoldsBench(t.Settlement, map, guild, tailorDef, 1), "ten robes fetched a journeyman");

            // Days of orders waiting bring one journeyman, and only one at a time.
            int many = (int)(2 * WorkBuildingTuning.JourneymanBacklogDays * WorkBuildingTuning.BenchWorkPerDay / robe.workAmount);
            stack.AddBill(new Bill_Production(robe) { repeatMode = BillRepeatMode.RepeatCount, repeatCount = many });
            Assert.True(fit.HoldsBench(t.Settlement, map, guild, tailorDef, 1), "days of orders and no journeyman");
            Assert.False(fit.HoldsBench(t.Settlement, map, guild, tailorDef, 2), "two journeymen at once");
        }

        [Fact]
        public void A_workshop_sets_up_a_masons_bench_only_where_there_is_stone_to_cut()
        {
            Town t = Founded("work-mason", "Classical");
            CoreMap map = t.Map;
            Clear(t, "TableStonecutter");
            foreach (ThingDef chunk in DefDatabase<ThingDef>.AllDefsListForReading.Where(d => d.defName.StartsWith("Chunk")).ToList())
            {
                Clear(t, chunk.defName);
                if (t.Settlement.StoreCountOf(chunk) > 0) t.Settlement.AddStore(chunk, -t.Settlement.StoreCountOf(chunk));
            }
            Assert.Empty(StonecutterInitiative.CuttableRecipesOn(map));
            PublicBuilding shop = Standing(t, "Plan_CraftWorkshop");
            ThingDef mason = Def("TableStonecutter");
            Assert.False(shop.def.FitOutWorker.HoldsBench(t.Settlement, map, shop, mason, 0), "a mason's bench with no stone to cut");

            IntVec3 band = SettlementReach.BandCell(map)!.Value;
            ThingDef granite = Def("ChunkGranite");
            IntVec3 c = map.AllCells.Where(x => Free(map, x, granite, band) && !shop.footprint.ExpandedBy(2).Contains(x))
                .OrderBy(x => (x - band).LengthHorizontalSquared).ThenBy(x => x.x).ThenBy(x => x.z).First();
            GenSpawn.Spawn(ThingMaker.MakeThing(granite), c, map);
            Assert.True(shop.def.FitOutWorker.HoldsBench(t.Settlement, map, shop, mason, 0), "stone lies to cut and no mason's bench");
        }

        [Fact]
        public void The_ironworks_fills_its_forge_spots_and_only_the_furnaces_the_town_already_smelts_at()
        {
            Town t = Founded("work-furnace", "Industrial", "CokeSmelting");
            CoreMap map = t.Map;
            Clear(t, "Bloomery", "SmeltingFurnace");
            PublicBuilding works = Standing(t, "Plan_Ironworks");
            PlanFitOutWorker fit = works.def.FitOutWorker;
            Assert.True(fit.HoldsBench(t.Settlement, map, works, Def("Smithy"), 1));
            Assert.False(fit.HoldsBench(t.Settlement, map, works, Def("Bloomery"), 0), "a cold furnace was lit");
            Assert.False(fit.HoldsBench(t.Settlement, map, works, Def("SmeltingFurnace"), 0));
            OwnBench(t, "Bloomery");
            Assert.True(fit.HoldsBench(t.Settlement, map, works, Def("Bloomery"), 0), "the town's bloomery is not taken in");
            Assert.False(fit.HoldsBench(t.Settlement, map, works, Def("SmeltingFurnace"), 0));
        }

        [Fact]
        public void A_finished_craft_workshop_plans_the_towns_tailors_bench_inside_and_leaves_the_masons_spot_empty()
        {
            Town t = Founded("work-fitout", "Classical");
            CoreMap map = t.Map;
            Clear(t, "TableTailor", "TableStonecutter");
            foreach (ThingDef chunk in DefDatabase<ThingDef>.AllDefsListForReading.Where(d => d.defName.StartsWith("Chunk")).ToList())
            {
                Clear(t, chunk.defName);
                if (t.Settlement.StoreCountOf(chunk) > 0) t.Settlement.AddStore(chunk, -t.Settlement.StoreCountOf(chunk));
            }
            OwnBench(t, "TableTailor");
            PublicBuilding shop = Standing(t, "Plan_CraftWorkshop");
            CivicWorksInitiative.Run(t.Settlement, map, mayStart: false);

            foreach ((ThingDef bench, IntVec3 cell, int _) in Spots(shop))
            {
                output.WriteLine(bench.defName + " at " + cell + ": " + string.Join(", ", map.thingGrid.ThingsListAt(cell).Select(x => x.def.defName)));
                Assert.True(shop.InteriorContains(cell));
                if (bench.defName == "TableTailor") Assert.True(Planned(map, cell, bench), "the tailor's bench was not planned inside");
                else Assert.False(Planned(map, cell, bench), "a mason's bench was planned with no stone to cut");
            }
        }

        // ---- a town renewing its forge into the ironworks ----

        [Fact]
        public void A_steam_age_town_renews_its_guild_workshop_as_an_ironworks_taking_in_its_forges_and_bloomery()
        {
            Town t = Founded("work-renew", "Industrial", "CokeSmelting");
            CoreMap map = t.Map;
            Clear(t, "Smithy", "Bloomery", "SmeltingFurnace");

            // The guild workshop stands from the Middle Ages with both forges inside it, and the bloomery in the yard.
            PublicBuilding old = Standing(t, "Plan_GuildWorkshop");
            foreach ((ThingDef bench, IntVec3 cell) in old.BenchSpots)
            {
                Spawn(t, bench, cell, old.rot);
                old.adoptedSpots.Add(cell);
            }
            ThingWithComps yardBloomery = OwnBench(t, "Bloomery");

            // The renewal itself (gated on research, size and stone) is the initiative's, tested with the guild
            // workshop; here the works is laid as that pass lays it, linked to the building it replaces.
            PublicBuilding? works = CivicWorksInitiative.TryPlan(map, map.settlementCompound!, Plan("Plan_Ironworks"));
            Assert.NotNull(works);
            works!.replacesId = old.id;
            old.replacedById = works.id;
            CivicWorksInitiative.PlaceShell(map, works);

            for (int i = 0; i < 40 * GenDate.TicksPerDay; i++)
            {
                t.Game.TickManager.DoSingleTick();
                if (i % 2500 != 0) continue;
                if (works.IsComplete && !CivicWorksInitiative.On(map).Contains(old)) break;
            }
            output.WriteLine("works complete " + works.IsComplete + ", old struck off " + !CivicWorksInitiative.On(map).Contains(old)
                + " on day " + Find.TickManager.TicksGame / GenDate.TicksPerDay);
            foreach ((ThingDef bench, IntVec3 cell, int _) in Spots(works))
            {
                output.WriteLine(bench.defName + " at " + cell + ": " + string.Join(", ", map.thingGrid.ThingsListAt(cell).Select(x => x.def.defName)));
            }
            Assert.True(works.IsComplete, "the ironworks never stood");
            Assert.DoesNotContain(old, CivicWorksInitiative.On(map));

            foreach ((ThingDef bench, IntVec3 cell, int _) in Spots(works))
            {
                bool stands = map.thingGrid.ThingsListAt(cell).Any(x => ReferenceEquals(x.def, bench));
                if (bench.defName == "SmeltingFurnace") Assert.False(Planned(map, cell, bench), "a clay furnace the town never had was built");
                else Assert.True(stands, bench.defName + " never moved into the ironworks");
            }
            Assert.True(yardBloomery.Destroyed
                || map.designationManager.DesignationOn(yardBloomery, global::SimWorld.Designations.PlayerDesignationDefOf.Deconstruct) != null,
                "the yard's bloomery was left standing beside the one inside");
        }
    }
}
