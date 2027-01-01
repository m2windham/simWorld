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
    /// Central redevelopment (buildings lane B8, <c>docs/design/dense-homes.md</c> §7 item 1,
    /// <see cref="DenseRedevelopment"/>): a crowded town that knows a denser form pulls down old houses near its door and
    /// builds a block of homes on their plots, one household lodging while the rest move in as the units stand.
    /// <para/>
    /// The town: a fixed map with its compound in the middle, every plot within the walk of its door (the first street
    /// and the two back streets it could open) holding a finished stone town house (<c>House_Medieval</c>, a form older
    /// than the terrace) with a couple in it, more couples waiting for a house, a dormitory with room to spare, food in
    /// the stores and stone in stock. The builders are played by <see cref="Builders"/>: each round takes down what is
    /// marked and raises what is planned.
    /// </summary>
    [Collection("GlobalDefs")]
    public class DenseRedevelopmentTests : ContentTestBase
    {
        public DenseRedevelopmentTests(CoreContentFixture content) : base(content)
        {
        }

        private static DwellingDef Rung(string defName) => DefDatabase<DwellingDef>.GetNamed(defName);

        private static HomeBlockDef Block(string defName) => DefDatabase<HomeBlockDef>.GetNamed(defName);

        /// <summary>Couples in the town: enough for every house and a few waiting.</summary>
        private const int Couples = 39;

        /// <summary>How far past the walk the town has built, in cells walked.</summary>
        private const int BuiltBeyondTheWalk = 8;

        private sealed class Town
        {
            public CoreMap Map = null!;
            public SettlementCompound Compound = null!;
            public Settlement Settlement = null!;
            public List<Dwelling> Old = new List<Dwelling>();
        }

        /// <summary>A crowded Industrial town of old stone houses (see the class summary). <paramref name="leaveFree"/>
        /// plots near the door stay open, nearest first.</summary>
        private Town Crowded(int leaveFree = 0, System.Action<Town>? beforeHouses = null)
        {
            var t = new Town { Map = new CoreMap(160, 160, TerrainDefOf.Soil) };
            t.Compound = t.Map.settlementCompound = SettlementCompound.WithInterior(new CellRect(74, 74, 8, 8));
            Find.ResearchManager.FinishProject(DefDatabase<ResearchProjectDef>.GetNamed("UrbanSanitation"));
            DwellingDef modern = DwellingMaterials.PlanToRaise(t.Map)!;
            Assert.Equal("House_Industrial", modern.defName);

            t.Settlement = new Settlement(WorldObjectDefOf.Settlement, 0, null, "Town", 0);
            for (int i = 0; i < Couples; i++)
            {
                Pawn a = NewHuman("A" + i), b = NewHuman("B" + i);
                t.Settlement.AddCitizen(a);
                t.Settlement.AddCitizen(b);
                Find.FamilyManager.FoundHousehold(a, b, 0);
            }
            beforeHouses?.Invoke(t);

            // Every plot the town has built on: the ones a detached house near the door could take, and a street's
            // length more beyond the walk, as a crowded town has spread. Nearest first.
            DwellingDef old = Rung("House_Medieval");
            var near = new List<(CellRect Plot, Rot4 Rot, int Walk)>();
            IEnumerable<(CellRect, Rot4)> plots = t.Compound.DwellingPlots(int.MaxValue, t.Map.Size)
                .Concat(t.Compound.BackStreetPlots(1, t.Map.Size)).Concat(t.Compound.BackStreetPlots(2, t.Map.Size));
            foreach ((CellRect plot, Rot4 rot) in plots)
            {
                CellRect footprint = DwellingPlanner.FootprintOn(plot, rot, modern.Size);
                if (DwellingPlanner.Overlaps(t.Map, footprint)) continue;
                int walk = DenseHomes.Walk(t.Compound, new Dwelling(modern, footprint, rot));
                if (walk <= DenseHomes.WalkCells + BuiltBeyondTheWalk) near.Add((plot, rot, walk));
            }
            near = near.OrderBy(p => p.Walk).ToList();
            int houses = near.Count - leaveFree;
            List<int> households = DwellingUtility.Households(t.Settlement).Keys.ToList();
            Assert.True(households.Count >= houses + 3, "the test wants couples still waiting: " + houses + " houses");
            Assert.True(t.Settlement.Citizens.Count < 80, "the test wants a town of terraces, not tenements");
            for (int i = leaveFree; i < near.Count; i++)
            {
                var d = new Dwelling(old, DwellingPlanner.FootprintOn(near[i].Plot, near[i].Rot, old.Size), near[i].Rot)
                {
                    completedTick = 1,
                    householdId = households[i - leaveFree],
                    bedsRequired = 2 + DwellingTuning.SpareBeds,
                };
                t.Compound.dwellings.Add(d);
                t.Old.Add(d);
            }
            t.Compound.EnsureDwellingIds();
            Build(t.Map, t.Old);

            // A dormitory for the couples still waiting and two more, food, and stone for a block with the reserve.
            Dormitory(t, 2 * (Couples - houses) + 3);
            t.Settlement.AddStore(DefDatabase<ThingDef>.GetNamed("MealSimple"), 3000);
            Stock(t.Map, Block("Block_Terrace"));
            Assert.Null(RenewalInitiative.WaitReason(t.Settlement, t.Map));
            Assert.Equal(leaveFree == 0, DenseHomes.Crowded(t.Map, t.Compound, modern));
            return t;
        }

        /// <summary>Every wall, door and bed of <paramref name="homes"/> spawned finished.</summary>
        private static void Build(CoreMap map, IEnumerable<Dwelling> homes)
        {
            foreach (Dwelling d in homes)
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

        /// <summary>Dormitory beds, finished, in the far corner of the map, until <paramref name="beds"/> stand there.</summary>
        private static void Dormitory(Town t, int beds)
        {
            int placed = 0;
            for (int z = 140; z > 100 && placed < beds; z -= 3)
            {
                for (int x = 4; x < 60 && placed < beds; x += 2)
                {
                    var c = new IntVec3(x, 0, z);
                    if (!GenConstruct.CanPlaceBlueprintAt(ConstructionThingDefOf.Bed, c, t.Map, out _)) continue;
                    GenSpawn.Spawn(ThingMaker.MakeThing(ConstructionThingDefOf.Bed, GenStuff.DefaultStuffFor(ConstructionThingDefOf.Bed)), c, t.Map);
                    placed++;
                }
            }
            Assert.Equal(beds, placed);
        }

        private static List<Thing> DormitoryBeds(CoreMap map) => map.listerThings.ThingsOfDef(ConstructionThingDefOf.Bed)
            .Where(b => !DwellingUtility.IsDwellingBed(b)).ToList();

        /// <summary>Twice what <paramref name="form"/>'s units cost, priced as renewal prices them, in stacks on the map.</summary>
        private static void Stock(CoreMap map, HomeBlockDef form)
        {
            var cost = new Dictionary<ThingDef, int>();
            foreach (DwellingDef unit in form.units)
            {
                var probe = new Dwelling(unit, new CellRect(0, 0, unit.Size.x, unit.Size.z), Rot4.North);
                foreach ((DwellingPartKind kind, IntVec3 _, Rot4 _) in probe.Parts)
                {
                    (ThingDef def, ThingDef? stuff) = DwellingUtility.PartDef(map, probe, kind);
                    if (def.MadeFromStuff) stuff ??= GenStuff.DefaultStuffFor(def);
                    if (kind != DwellingPartKind.Wall && def.MadeFromStuff) stuff = GenStuff.DefaultStuffFor(def) ?? stuff;
                    foreach (ThingDefCountClass c in def.CostListAdjusted(stuff)) cost[c.thingDef] = (cost.TryGetValue(c.thingDef, out int n) ? n : 0) + c.count;
                }
            }
            int x = 100;
            foreach (KeyValuePair<ThingDef, int> kv in cost)
            {
                int left = kv.Value * 2;
                for (int z = 140; left > 0; z--)
                {
                    Thing stack = ThingMaker.MakeThing(kv.Key);
                    stack.stackCount = System.Math.Min(left, System.Math.Max(1, kv.Key.stackLimit));
                    left -= stack.stackCount;
                    GenSpawn.Spawn(stack, new IntVec3(x, 0, z), map);
                }
                x += 2;
            }
        }

        /// <summary>One round of the builders: households move into what is finished, what is marked comes down, what is
        /// planned goes up.</summary>
        private static void Builders(Town t)
        {
            CoreMap map = t.Map;
            DwellingUtility.AssignHomes(t.Settlement, map);
            DwellingPlanner.Demolish(map, t.Compound);
            foreach (Thing thing in map.listerThings.AllThings.ToList())
            {
                if (thing.Spawned && map.designationManager.DesignationOn(thing, PlayerDesignationDefOf.Deconstruct) != null) thing.Destroy(DestroyMode.Vanish);
            }
            DwellingPlanner.Demolish(map, t.Compound);
            DwellingPlanner.Repair(map);
            foreach (Dwelling d in t.Compound.dwellings.ToList())
            {
                if (d.beingDemolished) continue;
                foreach ((DwellingPartKind kind, IntVec3 cell, Rot4 rot) in d.Parts)
                {
                    if (map.thingGrid.ThingsListAt(cell).FirstOrDefault(x => x is Blueprint) is not Blueprint bp) continue;
                    ThingDef def = bp.EntityToBuild;
                    ThingDef? stuff = def.MadeFromStuff ? bp.stuffToUse ?? GenStuff.DefaultStuffFor(def) : null;
                    bp.Destroy(DestroyMode.Cancel);
                    GenSpawn.Spawn(ThingMaker.MakeThing(def, stuff), cell, map, rot);
                }
            }
            DwellingUtility.AssignHomes(t.Settlement, map);
        }

        private static Dwelling? HomeOf(Town t, int household) => t.Compound.dwellings.FirstOrDefault(d => d.householdId == household);

        private static List<Dwelling> BlockUnits(Town t) => t.Compound.dwellings.Where(d => d.blockId != 0).ToList();

        /// <summary>Every household on the site has a home the whole way through: its old house standing whole until it
        /// moves, or its unit, and whoever has no finished home has a dormitory bed.</summary>
        private static void AssertEveryoneHoused(Town t, IReadOnlyList<int> households)
        {
            foreach (int h in households)
            {
                Dwelling? home = HomeOf(t, h);
                Assert.True(home != null, "household " + h + " has no home");
                Assert.False(home!.beingDemolished, "household " + h + "'s home is coming down round it");
                if (home.blockId == 0) Assert.True(home.IsComplete(t.Map), "household " + h + " lives in a broken house");
            }
            int living = t.Settlement.Citizens.Count(p => !p.Dead);
            int unhoused = living - DwellingUtility.HousedCitizens(t.Settlement, t.Map);
            Assert.True(DormitoryBeds(t.Map).Count >= unhoused, "the dormitory has " + DormitoryBeds(t.Map).Count + " beds for " + unhoused);
        }

        [Fact]
        public void A_crowded_town_that_knows_the_terrace_rebuilds_three_old_central_houses_as_a_terrace_and_every_household_ends_up_housed()
        {
            Town t = Crowded();
            List<int> waitingBefore = DwellingUtility.Households(t.Settlement).Keys.Where(h => HomeOf(t, h) == null).ToList();
            Assert.NotEmpty(waitingBefore);

            Dwelling? first = RenewalInitiative.TryRenewOne(t.Settlement, t.Map);

            Assert.NotNull(first);
            List<Dwelling> units = BlockUnits(t);
            Assert.Equal(4, units.Count);
            Assert.All(units, u => Assert.Equal("Home_Terrace", u.def.defName));
            Assert.True(DenseHomes.Walk(t.Compound, units) <= DenseHomes.WalkCells, "the block is not near the door");
            Assert.True(DenseRedevelopment.UnderWay(t.Map));
            List<Dwelling> site = t.Old.Where(d => d.replacedById != 0 || d.beingDemolished).ToList();
            Assert.Equal(3, site.Count);
            Assert.Contains(first, site);
            // One household lodges; the other two keep their houses until their units stand.
            Assert.Single(site, d => d.beingDemolished);
            Assert.Equal(2, site.Count(d => !d.beingDemolished && d.householdId != Pawn_RelationsTracker.None));
            var siteHouseholds = site.Select(d => d.beingDemolished ? units.First(u => u.id == d.replacedById).householdId : d.householdId).ToList();
            Assert.Equal(3, siteHouseholds.Distinct().Count());
            // Nothing is planned on ground an old house still stands on.
            Assert.DoesNotContain(t.Map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint),
                bp => site.Any(d => !d.beingDemolished && d.footprint.Contains(bp.Position)));
            // One at a time.
            Assert.Null(DenseRedevelopment.TryStart(t.Settlement, t.Map));

            var siteFootprints = site.Select(d => d.footprint).ToList();
            for (int round = 0; round < 12 && (site.Any(t.Compound.dwellings.Contains) || units.Any(u => !u.IsComplete(t.Map))); round++)
            {
                Builders(t);
                AssertEveryoneHoused(t, siteHouseholds);
            }

            Assert.All(site, d => Assert.DoesNotContain(d, t.Compound.dwellings));
            Assert.All(units, u => Assert.True(u.IsComplete(t.Map)));
            Assert.All(siteHouseholds, h => Assert.Contains(HomeOf(t, h), units));
            // The fourth unit houses the next household that was waiting.
            Dwelling spare = units.Single(u => !siteHouseholds.Contains(u.householdId));
            Assert.Equal(waitingBefore[0], spare.householdId);
            Assert.False(DenseRedevelopment.UnderWay(t.Map));
            // What the old houses stood on beyond the block is bare.
            foreach (CellRect f in siteFootprints)
            {
                Assert.DoesNotContain(f.Cells, c => !units.Any(u => u.footprint.Contains(c))
                    && t.Map.thingGrid.ThingsListAt(c).Any(x => x.def.category == ThingCategory.Building));
            }
        }

        [Fact]
        public void A_town_with_free_plots_near_its_door_pulls_nothing_down()
        {
            Town t = Crowded(leaveFree: 3);

            RenewalInitiative.TryRenewOne(t.Settlement, t.Map);

            Assert.Empty(BlockUnits(t));
            Assert.All(t.Old, d => Assert.False(d.beingDemolished));
            Assert.DoesNotContain(t.Old, d => d.replacedById != 0 && t.Compound.DwellingById(d.replacedById)!.blockId != 0);
        }

        [Theory]
        [InlineData("beds")]
        [InlineData("food")]
        public void A_town_short_of_beds_or_food_waits_and_goes_ahead_once_it_has_them(string shortOf)
        {
            Town t = Crowded();
            var extra = new List<Pawn>();
            ThingDef meal = DefDatabase<ThingDef>.GetNamed("MealSimple");
            if (shortOf == "beds")
            {
                // Newcomers, more than every bed in the town.
                int beds = t.Map.listerThings.ThingsOfDef(ConstructionThingDefOf.Bed).Count;
                int citizens = t.Settlement.Citizens.Count;
                for (int i = 0; i <= beds - citizens; i++)
                {
                    Pawn p = NewHuman("N" + i);
                    t.Settlement.AddCitizen(p);
                    extra.Add(p);
                }
                Assert.Equal(RenewalInitiative.BedsShort, RenewalInitiative.WaitReason(t.Settlement, t.Map));
            }
            else
            {
                t.Settlement.AddStore(meal, -t.Settlement.StoreCountOf(meal));
                Assert.Equal(RenewalInitiative.FoodShort, RenewalInitiative.WaitReason(t.Settlement, t.Map));
            }

            RenewalInitiative.TryRenewOne(t.Settlement, t.Map);
            Assert.Null(DenseRedevelopment.TryStart(t.Settlement, t.Map));
            Assert.Empty(BlockUnits(t));
            Assert.All(t.Old, d => Assert.False(d.beingDemolished || d.replacedById != 0));

            foreach (Pawn p in extra) t.Settlement.RemoveCitizen(p);
            if (shortOf == "food") t.Settlement.AddStore(meal, 3000);
            Assert.NotNull(DenseRedevelopment.TryStart(t.Settlement, t.Map));
            Assert.Equal(4, BlockUnits(t).Count);
        }

        [Fact]
        public void With_no_dormitory_place_to_spare_nobody_is_put_out_to_lodge()
        {
            Town t = Crowded();
            HomeBlockDef terrace = Block("Block_Terrace");
            DenseRedevelopment.Site nearest = DenseRedevelopment.FindSite(t.Settlement, t.Map, t.Compound, terrace)!;
            Assert.True(nearest.lodgers > 0, "the nearest site wants somebody to lodge");
            // The dormitory holds only those already in it.
            int unhoused = t.Settlement.Citizens.Count - DwellingUtility.HousedCitizens(t.Settlement, t.Map);
            foreach (Thing bed in DormitoryBeds(t.Map).Skip(unhoused)) bed.DeSpawn();
            Assert.Null(RenewalInitiative.WaitReason(t.Settlement, t.Map));
            Assert.False(RenewalInitiative.CanLodge(t.Settlement, t.Map, 1));

            // Only a site where nobody need lodge may be taken: beside a free plot, the first unit goes up there and
            // every household keeps its house until its own unit stands.
            DenseRedevelopment.Site site = DenseRedevelopment.FindSite(t.Settlement, t.Map, t.Compound, terrace)!;
            Assert.NotNull(site);
            Assert.Equal(0, site.lodgers);
            Assert.True(site.walk >= nearest.walk);
            Assert.NotNull(DenseRedevelopment.TryStart(t.Settlement, t.Map));
            Assert.DoesNotContain(t.Old, d => d.beingDemolished);
            Assert.All(t.Old.Where(d => d.replacedById != 0), d => Assert.NotEqual(Pawn_RelationsTracker.None, d.householdId));
        }

        [Fact]
        public void A_save_made_mid_redevelopment_loads_with_every_move_where_it_was()
        {
            Town t = Crowded();
            Assert.NotNull(DenseRedevelopment.TryStart(t.Settlement, t.Map));
            Builders(t); // the lodger's house comes down and its unit is planned
            Assert.True(DenseRedevelopment.UnderWay(t.Map));

            string xml = Scribe.SaveToString(t.Map, "map");
            CoreMap loaded = Scribe.Load<CoreMap>(xml, "map", out IReadOnlyList<string> errors);
            Assert.Empty(errors);

            static List<string> Homes(CoreMap m) => DwellingUtility.DwellingsOn(m).Select(d =>
                d.def.defName + "@" + d.footprint + "#" + d.id + " b" + d.blockId + " h" + d.householdId + " r" + d.replacesId + ">" + d.replacedById
                + (d.beingDemolished ? " down" : "") + " beds" + d.bedsRequired + (DwellingPlanner.WaitsForOldToClear(m, d) ? " waits" : "")).ToList();
            Assert.Equal(Homes(t.Map), Homes(loaded));
            Assert.Contains(Homes(loaded), h => h.Contains(" waits"));
            Assert.True(DenseRedevelopment.UnderWay(loaded));
            Assert.Equal(xml, Scribe.SaveToString(loaded, "map"));
        }

        [Fact]
        public void A_row_standing_beside_the_old_houses_keeps_every_wall_including_those_it_shares()
        {
            // The two plots nearest the door each way along the first street hold a Bronze row instead of houses: a
            // standing block, its units sharing their side walls.
            List<Dwelling> row = new List<Dwelling>();
            Town t = Crowded(beforeHouses: town =>
            {
                CellRect plot = town.Compound.DwellingPlots(1, town.Map.Size).First().Plot;
                Rot4 rot = town.Compound.DwellingPlots(1, town.Map.Size).First().Rot;
                HomeBlockDef bronze = Block("Block_RowBronze");
                var rect = rot == Rot4.South
                    ? new CellRect(plot.minX, plot.maxZ - bronze.Size.z + 1, bronze.Size.x, bronze.Size.z)
                    : new CellRect(plot.minX, plot.minZ, bronze.Size.x, bronze.Size.z);
                row = DenseHomes.UnitsOn(bronze, rect, rot);
                List<int> households = DwellingUtility.Households(town.Settlement).Keys.ToList();
                for (int i = 0; i < row.Count; i++)
                {
                    row[i].completedTick = 1;
                    row[i].householdId = households[households.Count - 1 - i];
                }
                town.Compound.dwellings.AddRange(row);
                DenseHomes.NameBlock(town.Compound, row);
                Build(town.Map, row);
            });
            // The houses were laid round it: none stands on it.
            Assert.DoesNotContain(t.Old, d => row.Any(r => !r.footprint.ClipInsideRect(d.footprint).IsEmpty));
            List<IntVec3> shared = row.Skip(1).SelectMany((u, i) => u.footprint.ClipInsideRect(row[i].footprint).Cells).ToList();
            Assert.NotEmpty(shared);

            Assert.NotNull(DenseRedevelopment.TryStart(t.Settlement, t.Map));
            List<Dwelling> units = BlockUnits(t).Where(u => !row.Contains(u)).ToList();
            Assert.Equal(4, units.Count);
            Assert.DoesNotContain(units, u => row.Any(r => !r.footprint.ClipInsideRect(u.footprint).IsEmpty));

            for (int round = 0; round < 12 && units.Any(u => !u.IsComplete(t.Map)); round++)
            {
                DwellingPlanner.Demolish(t.Map, t.Compound);
                Assert.DoesNotContain(row.SelectMany(r => r.footprint.Cells), c => t.Map.thingGrid.ThingsListAt(c)
                    .Any(x => t.Map.designationManager.DesignationOn(x, PlayerDesignationDefOf.Deconstruct) != null));
                Builders(t);
            }
            Assert.All(units, u => Assert.True(u.IsComplete(t.Map)));
            Assert.All(row, r => Assert.True(r.IsComplete(t.Map)));
            Assert.All(shared, c => Assert.True(Dwelling.IsBuilt(t.Map, DwellingPartKind.Wall, c), "shared wall gone at " + c));
        }

        [Fact]
        public void The_plan_lodges_one_household_of_three_and_none_when_a_house_on_the_site_stands_empty()
        {
            Town t = Crowded();
            DenseRedevelopment.Site site = DenseRedevelopment.FindSite(t.Settlement, t.Map, t.Compound, Block("Block_Terrace"))!;
            Assert.NotNull(site);
            Assert.Equal(3, site.houses.Count);
            Assert.Equal(1, site.lodges.Count(l => l));
            Assert.Equal(2, site.lodgers);
            Assert.Equal(3, site.unitOf.Distinct().Count());

            var households = DwellingUtility.Households(t.Settlement);
            households.Remove(site.houses[1].householdId); // that couple has died out
            Assert.True(DenseRedevelopment.PlanMoves(site, households));
            Assert.Equal(0, site.lodgers);
            Assert.Equal(-1, site.unitOf[1]);
        }
    }
}
