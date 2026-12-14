using System.Collections.Generic;
using System.Linq;

using SimWorld.Building;
using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.Work;
using SimWorld.World;
using SimWorld.World.Gen;

using Xunit;

using CoreBuilding = SimWorld.Building.Building;
using CoreMap = SimWorld.Map.Map;
using CoreWorld = SimWorld.World.World;

namespace SimWorld.Tests.Building
{
    /// <summary>
    /// Where no wood can come, a hide flap is renewed in what the town has instead (<see cref="MaterialLadder.DoorStuffToSpareFor"/>).
    /// Measured: the builder run on seed 99, a treeless hot steppe, learned Masonry on day 170 and held 490 cut stone
    /// blocks on day 179, and every door in town stayed a hide flap, because the renewal waited on logs that no tree on
    /// the map could give. Neolithic Orkney closed its doorways with stone slabs; an iron door came only with cheap iron.
    /// These pin: stone once the town can build in it, wood still first wherever it can come, the same margin and pacing
    /// as the plank door, iron only beyond the town's own store of it, and never bronze.
    /// </summary>
    [Collection("GlobalDefs")]
    public class TreelessDoorRenewalTests : ContentTestBase
    {
        public TreelessDoorRenewalTests(CoreContentFixture content) : base(content)
        {
        }

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static ThingDef Hides => Def("Leather_Plain");

        private static ThingDef Limestone => Def("BlocksLimestone");

        private static ThingDef Granite => Def("BlocksGranite");

        private static ThingDef Door => CompoundThingDefOf.Door;

        /// <summary>What a door in <paramref name="stuff"/> is held to: its cost, with renewal's reserve.</summary>
        private static int Reserve(ThingDef stuff) =>
            (int)System.Math.Ceiling(Door.CostListCountFor(stuff, stuff) * RenewalTuning.MaterialReserve);

        private static void Learn(params string[] projects)
        {
            foreach (string p in projects) Find.ResearchManager.FinishProject(DefDatabase<ResearchProjectDef>.GetNamed(p));
        }

        private static Faction Ours() => new Faction(DefDatabase<FactionDef>.GetNamed("PlayerCivilization"), "Ours", "F_Ours");

        private static void Spawn(CoreMap map, ThingDef def, int count, IntVec3 at)
        {
            Thing thing = ThingMaker.MakeThing(def);
            thing.stackCount = count;
            GenSpawn.Spawn(thing, at, map);
        }

        private static CoreBuilding HideDoor(CoreMap map, IntVec3 cell, Faction faction)
        {
            var door = (CoreBuilding)GenSpawn.Spawn(ThingMaker.MakeThing(Door, Hides), cell, map);
            door.SetFaction(faction);
            return door;
        }

        private static IEnumerable<Blueprint> DoorSites(CoreMap map) =>
            map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint).OfType<Blueprint>().Where(b => ReferenceEquals(b.EntityToBuild, Door));

        private static void PlantTrees(CoreMap map, int count)
        {
            foreach (IntVec3 c in map.AllCells.Where(x => x.x % 3 == 0 && x.z < 6 && map.thingGrid.ThingsListAt(x).Count == 0 && GenGrid.Standable(x, map)).Take(count).ToList())
            {
                var tree = (Plant)GenSpawn.Spawn(ThingMaker.MakeThing(Def("Plant_TreePoplar")), c, map);
                tree.Growth = 1f;
            }
        }

        [Fact]
        public void With_masonry_a_treeless_town_sets_a_stone_door_for_the_flap_and_the_doorway_is_never_open()
        {
            var map = new CoreMap(30, 30, TerrainDefOf.Soil);
            Faction ours = Ours();
            var doorCell = new IntVec3(15, 0, 15);
            CoreBuilding flap = HideDoor(map, doorCell, ours);
            Spawn(map, Limestone, Reserve(Limestone) * 3, new IntVec3(5, 0, 5));
            Spawn(map, Granite, Reserve(Granite), new IntVec3(6, 0, 5));
            Assert.False(ObtainableStuff.WoodCanCome(map, Door));
            uint draws = Rand.Current.Iterations;

            // Blocks in hand, but the town cannot yet dress and fit stone: the flap stays (no door the age could not make).
            Assert.Null(MaterialLadder.DoorStuffToSpareFor(map, Door));
            Assert.Equal(0, MaterialLadder.ReplaceMakeshiftDoors(map, 1));
            Assert.Empty(DoorSites(map));

            // Masonry learned: a stone door is planned over the flap, in the stone the town has most of.
            Learn("Masonry");
            Assert.Equal(1, MaterialLadder.ReplaceMakeshiftDoors(map, 1));
            Blueprint site = Assert.Single(DoorSites(map));
            Assert.Same(Limestone, site.stuffToUse);
            Assert.Same(flap, GenConstruct.ThingToReplace(site));
            Assert.Equal(draws, Rand.Current.Iterations);

            // A builder hangs it; the flap holds the doorway until the stone door stands.
            Pawn builder = NewHuman("Builder");
            builder.SetFaction(ours);
            builder.skills!.GetSkill(SkillDefOf.Construction)!.Level = 20;
            GenSpawn.Spawn(builder, new IntVec3(6, 0, 6), map);
            for (int step = 0; step < 80 && map.listerThings.ThingsOfDef(Door).Any(d => ReferenceEquals(d.Stuff, Hides)); step++)
            {
                RunTicks(50, builder);
                Assert.IsAssignableFrom<SimWorld.Building.Door>(map.edificeGrid[doorCell]);
            }
            Thing door = Assert.Single(map.listerThings.ThingsOfDef(Door));
            Assert.Same(Limestone, door.Stuff);
            Assert.Equal(doorCell, door.Position);
            Assert.False(flap.Spawned);
            Assert.Same(ours, door.Faction);
            Assert.True(door.MaxHitPoints > flap.MaxHitPoints, "a stone door outlasts the flap it replaced");
            Assert.Equal(0, MaterialLadder.ReplaceMakeshiftDoors(map, 1));
        }

        [Fact]
        public void Wood_stays_first_where_it_can_come_and_stone_is_held_to_the_same_margin_and_pacing()
        {
            var map = new CoreMap(30, 30, TerrainDefOf.Soil);
            Faction ours = Ours();
            HideDoor(map, new IntVec3(15, 0, 15), ours);
            HideDoor(map, new IntVec3(19, 0, 15), ours);
            Learn("Masonry");

            // One block short of the reserve: nothing.
            Spawn(map, Limestone, Reserve(Limestone) - 1, new IntVec3(5, 0, 8));
            Assert.Equal(0, MaterialLadder.ReplaceMakeshiftDoors(map, 2));

            // Exactly the reserve: one door, and the second is not planned on what the first has claimed.
            Spawn(map, Limestone, 1, new IntVec3(6, 0, 8));
            Assert.Equal(1, MaterialLadder.ReplaceMakeshiftDoors(map, 2));
            Assert.Single(DoorSites(map));
            Assert.Equal(0, MaterialLadder.ReplaceMakeshiftDoors(map, 2));

            // A grown tree line beside the stone: the town waits for timber rather than set stone.
            var wooded = new CoreMap(30, 30, TerrainDefOf.Soil);
            HideDoor(wooded, new IntVec3(15, 0, 15), ours);
            Spawn(wooded, Limestone, Reserve(Limestone) * 4, new IntVec3(5, 0, 8));
            PlantTrees(wooded, 6);
            Assert.True(ObtainableStuff.WoodCanCome(wooded, Door));
            Assert.Null(MaterialLadder.DoorStuffToSpareFor(wooded, Door));
            Assert.Equal(0, MaterialLadder.ReplaceMakeshiftDoors(wooded, 1));
            ThingDef wood = Def("WoodLog");
            Spawn(wooded, wood, Reserve(wood), new IntVec3(7, 0, 8));
            Assert.Equal(1, MaterialLadder.ReplaceMakeshiftDoors(wooded, 1));
            Assert.Same(wood, Assert.Single(DoorSites(wooded)).stuffToUse);
        }

        [Fact]
        public void The_players_own_hide_door_is_left_alone_with_stone_and_iron_to_spare()
        {
            var map = new CoreMap(30, 30, TerrainDefOf.Soil);
            CoreBuilding chosen = HideDoor(map, new IntVec3(15, 0, 15), Ours());
            chosen.stuffChosenByPlayer = true;
            Learn("Masonry");
            Spawn(map, Limestone, Reserve(Limestone) * 4, new IntVec3(5, 0, 8));
            Spawn(map, Def("Steel"), Reserve(Def("Steel")) * 4, new IntVec3(6, 0, 8));

            Assert.Equal(0, MaterialLadder.ReplaceMakeshiftDoors(map, 2));
            Assert.Empty(DoorSites(map));
        }

        [Fact]
        public void Without_stone_a_bulk_metal_to_spare_hangs_the_door_and_bronze_never_does()
        {
            var map = new CoreMap(30, 30, TerrainDefOf.Soil);
            HideDoor(map, new IntVec3(15, 0, 15), Ours());
            ThingDef bronze = Def("Bronze");
            ThingDef steel = Def("Steel");

            // Bronze and copper by the heap: too dear for a household door.
            Spawn(map, bronze, Reserve(bronze) * 10, new IntVec3(5, 0, 8));
            Spawn(map, Def("Copper"), Reserve(Def("Copper")) * 10, new IntVec3(6, 0, 8));
            Assert.Null(MaterialLadder.DoorStuffToSpareFor(map, Door));
            Assert.Equal(0, MaterialLadder.ReplaceMakeshiftDoors(map, 1));

            // Steel to the reserve: a steel door.
            Spawn(map, steel, Reserve(steel), new IntVec3(7, 0, 8));
            Assert.Equal(1, MaterialLadder.ReplaceMakeshiftDoors(map, 1));
            Assert.Same(steel, Assert.Single(DoorSites(map)).stuffToUse);
        }

        [Fact]
        public void Iron_goes_into_a_door_only_beyond_the_towns_own_store_of_it()
        {
            CoreWorld world = WorldGenerator.GenerateWorld(
                "treeless-doors", 0.3f, OverallRainfall.Normal, OverallTemperature.Normal,
                OverallPopulation.Normal, "TreelessDoors", 2, soloStart: true);
            Find.World = world;
            Faction faction = world.factions.First();
            int tile = Enumerable.Range(0, world.grid.TilesCount).First(i => !world.grid.Tiles[i].WaterCovered);
            Settlement town = SettlementFounder.Found(world, tile, faction, 20, new RandomStream(99), "Flagstone");
            CoreMap map = town.EnterMap(world);

            // Treeless: no tree, no log, nothing waiting on a site.
            ThingDef wood = Def("WoodLog");
            foreach (Thing t in map.listerThings.ThingsInGroup(ThingRequestGroup.HarvestablePlant).ToList())
            {
                if (ReferenceEquals(t.def.plant?.harvestedThingDef, wood)) t.Destroy();
            }
            foreach (Thing t in map.listerThings.ThingsOfDef(wood).ToList()) t.Destroy();
            town.SetStoreCount(wood, 0);
            foreach (Thing site in map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint)
                .Concat(map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingFrame)).ToList()) site.Destroy();
            Assert.False(ObtainableStuff.WoodCanCome(map, Door));

            IntVec3 band = SettlementReach.BandCell(map)!.Value;
            IntVec3 cell = GenRadial.RadialCellsAround(band, 12f, true)
                .First(c => GenGrid.InBounds(c, map) && GenGrid.Standable(c, map) && map.thingGrid.ThingsListAt(c).Count == 0);
            HideDoor(map, cell, faction);

            // The Iron age: the town keeps a store of iron, and its ore is in hand.
            Learn("Copper", "Bronze", "Iron");
            town.AddStore(Def("IronOre"), 500);
            ThingDef iron = Def("Iron");
            int keep = MetalStore.Target(map, iron);
            Assert.True(keep > 0);

            // The store and a door's worth over it, less one: the store is not hung in doorways.
            town.AddStore(iron, keep + Reserve(iron) - 1);
            Assert.Null(MaterialLadder.IronToSpareFor(map, Door));
            Assert.Equal(0, MaterialLadder.ReplaceMakeshiftDoors(map, 1));

            town.AddStore(iron, 1);
            Assert.Same(iron, MaterialLadder.DoorStuffToSpareFor(map, Door));
            Assert.Equal(1, MaterialLadder.ReplaceMakeshiftDoors(map, 1));
            Assert.Same(iron, Assert.Single(DoorSites(map)).stuffToUse);
        }
    }
}
