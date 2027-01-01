using System.Collections.Generic;
using System.Linq;

using SimWorld.Building;
using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.Designations;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.World;

using Xunit;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.Building
{
    /// <summary>
    /// Dense homes (buildings lane B8, <c>docs/design/dense-homes.md</c>): the age opens a denser form of home and
    /// crowding decides whether the town uses it. A block is a row of ordinary dwellings, one per household, sharing
    /// their side walls (<see cref="HomeBlockDef"/>, <see cref="DenseHomes"/>).
    /// </summary>
    [Collection("GlobalDefs")]
    public class DenseHomesTests : ContentTestBase
    {
        public DenseHomesTests(CoreContentFixture content) : base(content)
        {
        }

        private static CoreMap NewMap() => new CoreMap(160, 160, TerrainDefOf.Soil);

        /// <summary>A compound in the middle of the map: its door at (82, 78), the street along z = 78.</summary>
        private static SettlementCompound CompoundOn(CoreMap map) =>
            map.settlementCompound = SettlementCompound.WithInterior(new CellRect(74, 74, 8, 8));

        private static HomeBlockDef Block(string defName) => DefDatabase<HomeBlockDef>.GetNamed(defName);

        private static DwellingDef Rung(string defName) => DefDatabase<DwellingDef>.GetNamed(defName);

        private static void Learn(params string[] projects)
        {
            foreach (string p in projects) Find.ResearchManager.FinishProject(DefDatabase<ResearchProjectDef>.GetNamed(p));
        }

        private static Settlement Couples(int couples)
        {
            var settlement = new Settlement(WorldObjectDefOf.Settlement, 0, null, "Village", 0);
            for (int i = 0; i < couples; i++)
            {
                Pawn a = NewHuman("A" + i), b = NewHuman("B" + i);
                settlement.AddCitizen(a);
                settlement.AddCitizen(b);
                Find.FamilyManager.FoundHousehold(a, b, 0);
            }
            return settlement;
        }

        /// <summary>Every plot near the door, on the first street and the two back streets the town could open,
        /// taken by a household's finished house (recorded, not built: a record is what the planner reads).
        /// <paramref name="leaveFree"/> plots stay open, nearest first.</summary>
        private static void TakePlotsNearTheDoor(CoreMap map, SettlementCompound compound, Settlement settlement, DwellingDef def, int leaveFree = 0)
        {
            var near = new List<Dwelling>();
            IEnumerable<(CellRect, Rot4)> plots = compound.DwellingPlots(int.MaxValue, map.Size)
                .Concat(compound.BackStreetPlots(1, map.Size)).Concat(compound.BackStreetPlots(2, map.Size));
            foreach ((CellRect plot, Rot4 rot) in plots)
            {
                var d = new Dwelling(def, DwellingPlanner.FootprintOn(plot, rot, def.Size), rot) { completedTick = 1 };
                if (DenseHomes.Walk(compound, d) <= DenseHomes.WalkCells) near.Add(d);
            }
            near.Sort((a, b) => DenseHomes.Walk(compound, a).CompareTo(DenseHomes.Walk(compound, b)));
            List<int> households = DwellingUtility.Households(settlement).Keys.ToList();
            for (int i = leaveFree; i < near.Count; i++)
            {
                near[i].householdId = households[i - leaveFree];
                compound.dwellings.Add(near[i]);
            }
        }

        /// <summary>Every wall, door and bed of <paramref name="units"/> spawned finished; a shared wall once.</summary>
        private static void Build(CoreMap map, IEnumerable<Dwelling> units)
        {
            foreach (Dwelling d in units)
            {
                foreach ((DwellingPartKind kind, IntVec3 cell, Rot4 rot) in d.Parts)
                {
                    if (Dwelling.IsBuilt(map, kind, cell)) continue;
                    (ThingDef def, ThingDef? stuff) = DwellingUtility.PartDef(map, d, kind);
                    if (def.MadeFromStuff) stuff ??= GenStuff.DefaultStuffFor(def);
                    GenSpawn.Spawn(ThingMaker.MakeThing(def, stuff), cell, map, rot);
                }
            }
        }

        private static List<Dwelling> Record(CoreMap map, SettlementCompound compound, HomeBlockDef form, CellRect rect, Rot4 rot)
        {
            List<Dwelling> units = DenseHomes.UnitsOn(form, rect, rot);
            compound.dwellings.AddRange(units);
            DenseHomes.NameBlock(compound, units);
            return units;
        }

        [Fact]
        public void The_dense_forms_stay_off_the_ladder_and_every_block_s_units_agree_on_the_walls_they_share()
        {
            Assert.Empty(Content.Result.Errors);
            Assert.Equal(9, DwellingUtility.Ladder.Count);
            Assert.DoesNotContain(DwellingUtility.Ladder, d => d.blockUnit);
            Assert.Equal(new IntVec2(7, 7), DwellingUtility.PlotSize); // the street's plots are what they were

            List<HomeBlockDef> forms = DefDatabase<HomeBlockDef>.AllDefsListForReading.ToList();
            Assert.Contains(forms, f => f.defName == "Block_Terrace");
            Assert.Contains(forms, f => f.defName == "Block_Tenement");
            Assert.Contains(forms, f => f.defName == "Block_ShopHouses");
            foreach (HomeBlockDef form in forms)
            {
                Assert.Empty(form.ConfigErrors());
                Assert.True(form.Size.z <= DwellingUtility.PlotSize.z, form.defName + " is deeper than a plot");
                Assert.True(form.Size.x <= 3 * (DwellingUtility.PlotSize.x + 1) - 1, form.defName + " is wider than three plots");
                Assert.All(form.units, u => Assert.True(u.blockUnit));
                foreach (EraDef era in DefDatabase<EraDef>.AllDefs) Assert.DoesNotContain(EraUnlocks.Dwellings(era), d => d.blockUnit);
            }
            Assert.False(Block("Block_Terrace").SharedEntrance);
            Assert.True(Block("Block_Tenement").SharedEntrance);
            Assert.True(Rung("Home_TenementMid").storeys > Rung("Home_Terrace").storeys);
            Assert.Equal(1, Rung("House_Industrial").storeys);
        }

        [Fact]
        public void A_town_picks_the_highest_form_it_knows_and_is_large_enough_for()
        {
            Assert.Null(DenseHomes.FormToBuild(200)); // nothing learned: no dense form
            Learn("UrbanSanitation");
            Assert.Null(DenseHomes.FormToBuild(39)); // a village keeps its houses
            Assert.Equal("Block_Terrace", DenseHomes.FormToBuild(40)!.defName);
            Assert.Equal("Block_Tenement", DenseHomes.FormToBuild(80)!.defName);
        }

        [Fact]
        public void The_walk_takes_in_the_first_two_plots_each_way_along_the_first_street_and_not_the_third()
        {
            CoreMap map = NewMap();
            SettlementCompound compound = CompoundOn(map);
            DwellingDef house = Rung("House_Industrial");
            List<int> walks = compound.DwellingPlots(12).Select(p =>
                DenseHomes.Walk(compound, new Dwelling(house, DwellingPlanner.FootprintOn(p.Plot, p.Rot, house.Size), p.Rot))).ToList();
            Assert.All(walks.Take(8), w => Assert.True(w <= DenseHomes.WalkCells, "walk " + w));
            Assert.All(walks.Skip(8), w => Assert.True(w > DenseHomes.WalkCells, "walk " + w));
        }

        [Fact]
        public void A_crowded_town_that_knows_the_terrace_builds_a_terrace_row_instead_of_a_house_at_the_edge()
        {
            CoreMap map = NewMap();
            SettlementCompound compound = CompoundOn(map);
            Learn("UrbanSanitation");
            Settlement settlement = Couples(20);
            DwellingDef house = DwellingMaterials.PlanToRaise(map)!;
            Assert.Equal("House_Industrial", house.defName);
            TakePlotsNearTheDoor(map, compound, settlement, house);
            int before = compound.dwellings.Count;
            Assert.True(before < 20, "the test wants households still waiting");
            Assert.True(DenseHomes.Crowded(map, compound, house));

            DwellingPlanner.Plan(settlement, map, dormitoryCovered: true);

            List<Dwelling> added = compound.dwellings.Skip(before).ToList();
            Assert.NotEmpty(added);
            Assert.All(added, d =>
            {
                Assert.Equal("Home_Terrace", d.def.defName);
                Assert.NotEqual(0, d.blockId);
            });
            List<Dwelling> first = added.Where(d => d.blockId == added[0].blockId).ToList();
            Assert.Equal(4, first.Count);
            // Neighbours share one column of wall, and each unit has its own street door.
            for (int i = 1; i < first.Count; i++)
            {
                Assert.Equal(1, first[i - 1].footprint.ClipInsideRect(first[i].footprint).width);
            }
            Assert.All(first, d => Assert.Single(DwellingDoorway.DoorFronts(d)));
            // Built for the households waiting, a bed each and one to spare.
            Assert.Equal(2 + DwellingTuning.SpareBeds, first[0].RequiredBeds);
            // Its blueprints are laid, and a shared wall has one blueprint, not two.
            List<IntVec3> planned = map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint)
                .Where(bp => first.Any(d => d.footprint.Contains(bp.Position))).Select(bp => bp.Position).ToList();
            Assert.NotEmpty(planned);
            Assert.Equal(planned.Count, planned.Distinct().Count());
        }

        [Fact]
        public void A_town_with_free_plots_near_its_door_keeps_raising_detached_houses_whatever_it_knows()
        {
            CoreMap map = NewMap();
            SettlementCompound compound = CompoundOn(map);
            Learn("UrbanSanitation");
            Settlement settlement = Couples(20);
            DwellingDef house = DwellingMaterials.PlanToRaise(map)!;
            TakePlotsNearTheDoor(map, compound, settlement, house, leaveFree: 6);
            int before = compound.dwellings.Count;
            Assert.False(DenseHomes.Crowded(map, compound, house));

            DwellingPlanner.Plan(settlement, map, dormitoryCovered: true);

            List<Dwelling> added = compound.dwellings.Skip(before).ToList();
            Assert.NotEmpty(added);
            Assert.All(added, d =>
            {
                Assert.Equal(0, d.blockId);
                Assert.Equal("House_Industrial", d.def.defName);
                Assert.True(DenseHomes.Walk(compound, d) <= DenseHomes.WalkCells);
            });
        }

        [Fact]
        public void The_last_free_plot_near_the_door_takes_a_house_and_only_then_does_the_town_build_together()
        {
            CoreMap map = NewMap();
            SettlementCompound compound = CompoundOn(map);
            Learn("UrbanSanitation");
            Settlement settlement = Couples(20);
            DwellingDef house = DwellingMaterials.PlanToRaise(map)!;
            TakePlotsNearTheDoor(map, compound, settlement, house, leaveFree: 1);
            int before = compound.dwellings.Count;

            DwellingPlanner.Plan(settlement, map, dormitoryCovered: true);

            List<Dwelling> added = compound.dwellings.Skip(before).ToList();
            Assert.Equal("House_Industrial", added[0].def.defName);
            Assert.Equal(0, added[0].blockId);
            Assert.True(DenseHomes.Walk(compound, added[0]) <= DenseHomes.WalkCells);
            Assert.True(added.Count > 1, "the town wants more homes than the one plot");
            Assert.All(added.Skip(1), d => Assert.NotEqual(0, d.blockId));
        }

        [Theory]
        [InlineData(0)] // North: the street to the south
        [InlineData(2)] // South: the street to the north, every unit's plan mirrored
        public void Every_household_of_a_tenement_gets_its_own_flat_with_its_own_door_room_and_beds(int facing)
        {
            CoreMap map = NewMap();
            SettlementCompound compound = CompoundOn(map);
            Settlement settlement = Couples(4);
            var rot = new Rot4(facing);
            List<Dwelling> flats = Record(map, compound, Block("Block_Tenement"), new CellRect(20, 20, 21, 7), rot);
            Build(map, flats);
            DwellingUtility.AssignHomes(settlement, map);

            Assert.Equal(4, flats.Select(f => f.householdId).Where(h => h != Pawn_RelationsTracker.None).Distinct().Count());
            Assert.All(flats, f =>
            {
                Assert.True(f.IsComplete(map));
                Assert.Equal(f.def.BedCount, f.Beds(map).Count);
                Assert.All(f.Beds(map), bed => Assert.True(f.InteriorContains(bed.Position)));
            });
            Assert.Equal(8, DwellingUtility.HousedCitizens(settlement, map));
            // Each flat is a room of its own: no two share a floor cell, and the hall is nobody's.
            for (int i = 0; i < flats.Count; i++)
            {
                for (int j = i + 1; j < flats.Count; j++) Assert.Empty(flats[i].Interior.Intersect(flats[j].Interior));
            }
            var hall = new IntVec3(25, 0, rot == Rot4.South ? 25 : 21);
            Assert.DoesNotContain(flats, f => f.InteriorContains(hall));
            // One door on the street for the four of them.
            Assert.Single(flats.SelectMany(DwellingDoorway.DoorFronts));
        }

        [Fact]
        public void A_row_house_renewed_on_its_own_plot_leaves_the_walls_it_shares_with_its_neighbours_standing()
        {
            CoreMap map = NewMap();
            SettlementCompound compound = CompoundOn(map);
            Learn("GuildHalls", "UrbanSanitation");
            Settlement settlement = Couples(4);
            List<Dwelling> row = Record(map, compound, Block("Block_ShopHouses"), new CellRect(20, 20, 21, 7), Rot4.North);
            Build(map, row);
            DwellingUtility.AssignHomes(settlement, map);
            Dwelling middle = row[1];
            Assert.Equal("Home_Terrace", DenseHomes.RowRenewalFor(middle)?.defName);
            // A flat behind a shared entrance is never renewed alone.
            Dwelling flat = DenseHomes.UnitsOn(Block("Block_Tenement"), new CellRect(0, 0, 21, 7), Rot4.North)[2];
            flat.blockId = 99;
            Assert.Null(DenseHomes.RowRenewalFor(flat));

            Dwelling replacement = DenseHomes.RenewRowInPlace(map, middle, Rung("Home_Terrace"))!;
            Assert.NotNull(replacement);
            Assert.Equal(middle.blockId, replacement.blockId);
            DwellingPlanner.Demolish(map, compound);

            bool Marked(IntVec3 c) => map.thingGrid.ThingsListAt(c).Any(t =>
                map.designationManager.DesignationOn(t, PlayerDesignationDefOf.Deconstruct) != null);
            CellRect f = middle.footprint;
            for (int z = f.minZ; z <= f.maxZ; z++)
            {
                Assert.False(Marked(new IntVec3(f.minX, 0, z)), "shared west wall marked at z " + z);
                Assert.False(Marked(new IntVec3(f.maxX, 0, z)), "shared east wall marked at z " + z);
            }
            Assert.True(Marked(new IntVec3(f.minX + 1, 0, f.maxZ)), "its own back wall is not coming down");

            // The builders take down what was marked; the old house is struck off, its neighbours still stand whole,
            // and the new one is planned between their walls without a blueprint on them.
            foreach (Thing t in map.listerThings.AllThings.ToList())
            {
                if (t.Spawned && map.designationManager.DesignationOn(t, PlayerDesignationDefOf.Deconstruct) != null) t.Destroy(DestroyMode.Deconstruct);
            }
            DwellingPlanner.Demolish(map, compound);
            Assert.DoesNotContain(middle, compound.dwellings);
            Assert.True(row[0].IsComplete(map));
            Assert.True(row[2].IsComplete(map));
            Assert.True(DwellingPlanner.Repair(map) > 0);
            List<IntVec3> planned = map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint).Select(bp => bp.Position).ToList();
            Assert.Contains(new IntVec3(f.minX + 1, 0, f.maxZ), planned);
            Assert.DoesNotContain(planned, c => c.x == f.minX || c.x == f.maxX);
        }

        [Fact]
        public void A_block_round_trips_through_Scribe()
        {
            CoreMap map = NewMap();
            SettlementCompound compound = CompoundOn(map);
            List<Dwelling> flats = Record(map, compound, Block("Block_Tenement"), new CellRect(20, 20, 21, 7), Rot4.South);

            string xml = Scribe.SaveToString(map, "map");
            CoreMap loaded = Scribe.Load<CoreMap>(xml, "map", out IReadOnlyList<string> errors);
            Assert.Empty(errors);

            static List<string> Homes(CoreMap m) => DwellingUtility.DwellingsOn(m)
                .Select(d => d.def.defName + "@" + d.footprint + "/" + d.rot + "#" + d.id + "b" + d.blockId).ToList();
            Assert.Equal(Homes(map), Homes(loaded));
            Assert.All(DwellingUtility.DwellingsOn(loaded), d => Assert.Equal(flats[0].id, d.blockId));
            Assert.Equal(xml, Scribe.SaveToString(loaded, "map"));
        }
    }
}
