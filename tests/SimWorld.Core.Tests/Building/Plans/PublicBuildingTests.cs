using System.Collections.Generic;
using System.Linq;

using SimWorld.Building;
using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.God.View;
using SimWorld.Map;
using SimWorld.Map.View;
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
    /// Public buildings (buildings lane B1, <c>simworld/backlog.md</c> item 138): a plan of walls, a door and a bench
    /// spot that the town raises round the forge it already works at, moving the bench inside new before old with its
    /// bills, and renewing it into the next form of its family.
    /// </summary>
    [Collection("GlobalDefs")]
    public class PublicBuildingTests : ContentTestBase
    {
        private readonly ITestOutputHelper output;

        public PublicBuildingTests(CoreContentFixture content, ITestOutputHelper output) : base(content)
        {
            this.output = output;
            NameUseChecker.Clear();
        }

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static BuildingPlanDef Plan(string name) => DefDatabase<BuildingPlanDef>.GetNamed(name);

        // ---- content ----

        [Fact]
        public void Every_plan_has_a_door_and_a_bench_for_each_bench_spot_and_its_family_climbs_with_the_ages()
        {
            IReadOnlyList<BuildingPlanDef> plans = CivicWorksInitiative.Plans;
            Assert.NotEmpty(plans);
            foreach (BuildingPlanDef p in plans)
            {
                Assert.True(p.Count(PlanPartKind.Door) > 0, p.defName + " has no door");
                Assert.Equal(p.Count(PlanPartKind.BenchSpot), p.benches.Count);
                Assert.NotNull(p.era);
            }
            foreach (IGrouping<string, BuildingPlanDef> family in plans.GroupBy(p => p.family))
            {
                List<BuildingPlanDef> climb = family.OrderBy(p => p.rung).ToList();
                for (int i = 1; i < climb.Count; i++)
                {
                    Assert.True(climb[i].era!.order >= climb[i - 1].era!.order, family.Key + ": a later rung belongs to an earlier age");
                    Assert.True(climb[i].minPopulation >= climb[i - 1].minPopulation, family.Key + ": a later rung needs fewer people");
                }
            }
        }

        [Fact]
        public void The_smiths_workshop_is_opened_by_bronze_and_named_in_its_research_letter()
        {
            BuildingPlanDef shop = Plan("Plan_SmithsWorkshop");
            Assert.Contains(shop.researchPrerequisites, r => r.defName == "Bronze");
            Assert.Equal("Forge", shop.family);
            Assert.Equal(new[] { "Smithy" }, shop.benches.Select(b => b.defName));
        }

        // ---- the plan on the ground ----

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        public void A_plan_turned_any_way_covers_its_footprint_once_with_its_front_on_the_side_it_faces(int turn)
        {
            BuildingPlanDef def = Plan("Plan_GuildWorkshop");
            var rot = new Rot4(turn);
            CellRect rect = PublicBuilding.FootprintAt(new IntVec3(10, 0, 20), def.Size, rot);
            var b = new PublicBuilding(def, rect, rot);
            var cells = new HashSet<IntVec3>();
            for (int z = 0; z < def.Size.z; z++)
            {
                for (int x = 0; x < def.Size.x; x++) Assert.True(cells.Add(b.CellAt(x, z)));
            }
            Assert.Equal(rect.Cells.ToHashSet(), cells);

            // The door is in the front row, so it lies on the edge the building faces out of.
            IntVec3 door = b.Spots(PlanPartKind.Door).Single();
            if (rot == Rot4.North) Assert.Equal(rect.minZ, door.z);
            if (rot == Rot4.South) Assert.Equal(rect.maxZ, door.z);
            if (rot == Rot4.East) Assert.Equal(rect.minX, door.x);
            if (rot == Rot4.West) Assert.Equal(rect.maxX, door.x);
            Assert.False(b.InteriorContains(door));
            Assert.All(b.BenchSpots, s => Assert.True(b.InteriorContains(s.Cell)));
        }

        [Fact]
        public void A_public_building_keeps_its_plan_its_links_and_its_adopted_spots_through_a_save()
        {
            var written = new PublicBuilding(Plan("Plan_GuildWorkshop"), new CellRect(4, 7, 5, 7), Rot4.East)
            {
                id = 3,
                completedTick = 1234,
                replacesId = 2,
                adoptedSpots = new List<IntVec3> { new IntVec3(5, 0, 9), new IntVec3(5, 0, 11) },
            };
            PublicBuilding read = Scribe.Load<PublicBuilding>(Scribe.SaveToString(written, "building"), "building");
            Assert.Same(written.def, read.def);
            Assert.Equal(written.footprint, read.footprint);
            Assert.Equal(Rot4.East, read.rot);
            Assert.Equal(3, read.id);
            Assert.Equal(1234, read.completedTick);
            Assert.Equal(2, read.replacesId);
            Assert.Equal(0, read.replacedById);
            Assert.Equal(written.adoptedSpots, read.adoptedSpots);
        }

        // ---- a town raising one ----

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

        private static ThingWithComps SmithyWithBills(Town t, out List<Bill> bills)
        {
            CoreMap map = t.Map;
            IntVec3 band = SettlementReach.BandCell(map)!.Value;
            ThingDef smithyDef = Def("Smithy");
            IntVec3 cell = map.AllCells.Where(c => c.x > 3 && c.z > 3 && c.x < map.Size.x - 4 && c.z < map.Size.z - 4)
                .Where(c => DwellingUtility.DwellingAt(map, c) == null && GenConstruct.CanPlaceBlueprintAt(smithyDef, c, map, out _))
                .Where(c => SettlementReach.CanReach(map, band, c))
                .OrderBy(c => (c - band).LengthHorizontalSquared).ThenBy(c => c.x).ThenBy(c => c.z).First();
            var smithy = (ThingWithComps)ThingMaker.MakeThing(smithyDef, Def("WoodLog"));
            smithy.SetFaction(t.Faction);
            GenSpawn.Spawn(smithy, cell, map);
            bills = smithyDef.AllRecipes.Take(2).Select(r => (Bill)new Bill_Production(r) { targetCount = 3 }).ToList();
            foreach (Bill b in bills) smithy.GetComp<CompBillGiver>()!.BillStack.AddBill(b);
            return smithy;
        }

        [Fact]
        public void A_carried_bill_list_arrives_whole_and_in_order()
        {
            Town t = Founded("plans-bills", "Classical");
            ThingWithComps from = SmithyWithBills(t, out List<Bill> bills);
            var to = (ThingWithComps)ThingMaker.MakeThing(Def("Smithy"), Def("WoodLog"));
            CivicWorksInitiative.CarryBills(from, to);
            BillStack stack = to.GetComp<CompBillGiver>()!.BillStack;
            Assert.Equal(bills, stack.Bills);
            Assert.All(stack.Bills, b => Assert.Same(stack, b.billStack));
            Assert.Empty(from.GetComp<CompBillGiver>()!.BillStack.Bills);
        }

        [Fact]
        public void A_town_with_no_forge_raises_no_smiths_workshop()
        {
            Town t = Founded("plans-noforge", "Classical");
            foreach (Thing s in t.Map.listerThings.ThingsOfDef(Def("Smithy")).ToList()) s.Destroy();
            CivicWorksInitiative.Run(t.Settlement, t.Map);
            // Other families (a temple, a hall) may start; none of the forge's.
            Assert.DoesNotContain(CivicWorksInitiative.On(t.Map), b => b.def.family == "Forge");
        }

        [Fact]
        public void A_bronze_age_town_walls_its_forge_in_and_the_smith_keeps_working_the_same_bills()
        {
            Town t = Founded("plans-forge", "Classical");
            CoreMap map = t.Map;
            ThingWithComps yard = SmithyWithBills(t, out List<Bill> _);

            CivicWorksInitiative.Run(t.Settlement, map);
            PublicBuilding shop = Assert.Single(CivicWorksInitiative.On(map));
            Assert.Equal("Plan_SmithsWorkshop", shop.def.defName);
            Assert.False(shop.footprint.Contains(yard.Position), "the shop was laid over the forge it is for");
            Assert.True(map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint).Any(b => shop.footprint.Contains(b.Position)),
                "nothing of the shop was planned");

            // A second pass plans nothing new: one building of a family at a time.
            CivicWorksInitiative.Run(t.Settlement, map);
            Assert.Single(CivicWorksInitiative.On(map));

            ThingWithComps? inside = null;
            for (int i = 0; i < 30 * GenDate.TicksPerDay; i++)
            {
                t.Game.TickManager.DoSingleTick();
                if (i % 2500 != 0) continue;
                IntVec3 spot = shop.BenchSpots.Single().Cell;
                inside = map.thingGrid.ThingsListAt(spot).OfType<ThingWithComps>().FirstOrDefault(x => ReferenceEquals(x.def, yard.def));
                if (inside != null && yard.Destroyed) break;
            }
            output.WriteLine("shop complete " + shop.IsComplete + ", bench inside " + (inside != null) + ", yard forge gone " + yard.Destroyed
                + " on day " + Find.TickManager.TicksGame / GenDate.TicksPerDay);
            Assert.True(shop.IsComplete, "the shop's walls never stood");
            Assert.NotNull(inside);
            Assert.True(shop.InteriorContains(inside!.Position));
            // The bills moved with the forge and the one inside carries on.
            // (The town's own outfitting may have changed them since, so their content is not pinned here; the
            // carry itself is, in A_carried_bill_list_arrives_whole_and_in_order.)
            BillStack stack = inside.GetComp<CompBillGiver>()!.BillStack;
            Assert.NotEmpty(stack.Bills);
            Assert.All(stack.Bills, b => Assert.Same(stack, b.billStack));
            Assert.True(yard.Destroyed || map.designationManager.DesignationOn(yard, global::SimWorld.Designations.PlayerDesignationDefOf.Deconstruct) != null,
                "the old forge in the yard was left standing");

            BuildingView view = MapViewSnapshot.CaptureBuildings(map).Buildings.Single(v => v.Role == BuildingRole.Public && v.Family == "Forge");
            Assert.Equal("Forge", view.Family);
            Assert.Equal(shop.id, view.PlanId);
            Assert.Equal("Bronze", view.EraDefName);
            Assert.True(view.IsComplete);
            Assert.Equal(shop.rot.ToString(), view.Facing);
        }

        [Fact]
        public void A_guild_town_renews_its_smiths_workshop_as_a_guild_workshop_and_pulls_the_old_one_down()
        {
            Town t = Founded("plans-renew", "Medieval", "GuildSystem");
            CoreMap map = t.Map;
            SmithyWithBills(t, out List<Bill> _);
            SettlementCompound compound = map.settlementCompound!;

            // The smith's workshop already stands, from the Bronze age, with the town's forge inside it.
            PublicBuilding? old = CivicWorksInitiative.TryPlan(map, compound, Plan("Plan_SmithsWorkshop"));
            Assert.NotNull(old);
            Pawn builder = t.Settlement.Citizens.First(p => p.Spawned && !p.Dead);
            foreach ((PlanPartKind kind, IntVec3 cell, Rot4 rot) in old!.Shell)
            {
                (ThingDef def, ThingDef? stuff) = CivicWorksInitiative.PartDef(map, old, kind);
                Thing part = ThingMaker.MakeThing(def, def.MadeFromStuff ? stuff ?? GenStuff.DefaultStuffFor(def) : null);
                part.SetFaction(t.Faction);
                GenSpawn.Spawn(part, cell, map, rot);
            }
            CivicWorksInitiative.Run(t.Settlement, map);
            Assert.True(old.IsComplete);

            PublicBuilding? guild = null;
            for (int i = 0; i < 40 * GenDate.TicksPerDay; i++)
            {
                t.Game.TickManager.DoSingleTick();
                if (i % 2500 != 0) continue;
                guild = CivicWorksInitiative.On(map).FirstOrDefault(b => b.def.defName == "Plan_GuildWorkshop");
                if (guild != null && guild.IsComplete && !CivicWorksInitiative.On(map).Contains(old)) break;
            }
            output.WriteLine("guild " + (guild != null) + " complete " + guild?.IsComplete + ", old struck off " + !CivicWorksInitiative.On(map).Contains(old)
                + " on day " + Find.TickManager.TicksGame / GenDate.TicksPerDay);
            Assert.NotNull(guild);
            foreach ((ThingDef bench, IntVec3 cell) in guild!.BenchSpots)
            {
                output.WriteLine("spot " + cell + ": " + string.Join(", ", map.thingGrid.ThingsListAt(cell).Select(x => x.def.defName)));
                foreach (Frame f in map.thingGrid.ThingsListAt(cell).OfType<Frame>())
                {
                    Pawn p = t.Settlement.Citizens.First(x => x.Spawned && !x.Dead);
                    output.WriteLine("  frame stuff " + f.Stuff?.defName + " still needs " + (f.Stuff == null ? -1 : f.MaterialStillNeeded(f.Stuff))
                        + " satisfied " + f.MaterialsFullySatisfied() + " work " + f.workDone + "/" + f.WorkToBuild
                        + " reach " + global::SimWorld.AI.Reachability.CanReach(p, f, global::SimWorld.AI.PathEndMode.Touch)
                        + " ledger " + (f.Stuff == null ? 0 : t.Settlement.StoreCountOf(f.Stuff)));
                }
            }
            IntVec3 doorCell = guild.Spots(PlanPartKind.Door).Single();
            output.WriteLine("guild " + guild.footprint + " facing " + guild.rot + ", door " + doorCell);
            foreach (IntVec3 n in GenAdj.CellsAdjacentCardinal(doorCell))
                output.WriteLine("  by the door " + n + " walkable " + map.pathGrid.Walkable(n) + ": " + string.Join(", ", map.thingGrid.ThingsListAt(n).Select(x => x.def.defName)));
            output.WriteLine("smithies: " + string.Join("; ", map.listerThings.ThingsOfDef(Def("Smithy")).Select(x => x.Position + " " + (map.designationManager.DesignationOn(x, global::SimWorld.Designations.PlayerDesignationDefOf.Deconstruct) != null))));
            Assert.True(guild.IsComplete, "the guild workshop never stood");
            Assert.DoesNotContain(old, CivicWorksInitiative.On(map));
            Assert.Equal(0, guild.replacesId);

            // The forge went through the old shop into the guild workshop: every one of the guild workshop's spots
            // holds a smithy, and the work goes on there. (A town that built more smithies than the guild holds keeps
            // the rest where they stand, as a real town keeps a smith working outside the guild's house.)
            // The town's own outfitting keeps setting bills in a live town, so which bills is not pinned here: A_carried_bill_list_arrives_whole_and_in_order).
            HashSet<IntVec3> spots = guild.BenchSpots.Select(sp => sp.Cell).ToHashSet();
            List<Thing> smithies = map.listerThings.ThingsOfDef(Def("Smithy")).ToList();
            Assert.NotEmpty(smithies);
            Assert.All(spots, c => Assert.Contains(smithies, sm => sm.Position == c));
            Assert.Contains(smithies.OfType<ThingWithComps>().Where(sm => spots.Contains(sm.Position)), sm => sm.GetComp<CompBillGiver>()!.BillStack.Bills.Count > 0);
        }
    }
}
