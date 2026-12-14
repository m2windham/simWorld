using System.Collections.Generic;
using System.Linq;

using SimWorld.Building;
using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Sim;
using SimWorld.Work;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.World;
using SimWorld.World.Gen;

using Xunit;

using CoreMap = SimWorld.Map.Map;
using CoreWorld = SimWorld.World.World;

namespace SimWorld.Tests.Building
{
    /// <summary>
    /// A doorway closed with what there is (backlog 113, <see cref="MakeshiftStuff"/>). On the playstyle bench's seed
    /// 99, a nearly treeless steppe, hide bedding let the first pit houses take their beds, but their doors still
    /// waited on logs no tree on the map could give. Real pit houses and earth lodges hung a hide flap or a woven mat
    /// in the doorway. These pin a door hung in hides or cloth only when no wood can come, a wooded map hanging wooden
    /// doors as before whatever hides lie about, and a flap being a worse door than planks.
    /// </summary>
    [Collection("GlobalDefs")]
    public class HideDoorTests : ContentTestBase
    {
        private static readonly IntVec3 HouseCorner = new IntVec3(20, 0, 10);

        public HideDoorTests(CoreContentFixture content) : base(content)
        {
        }

        private static ThingDef Def(string name) => DefDatabase<ThingDef>.GetNamed(name);

        private static ThingDef Wood => Def("WoodLog");

        private static ThingDef Hides => Def("Leather_Plain");

        private static ThingDef Cloth => Def("Cloth");

        private static ThingDef Door => CompoundThingDefOf.Door;

        private static int DoorHides => Door.CostListCountFor(Hides, Hides);

        private static void Spawn(CoreMap map, ThingDef def, int count, IntVec3 at)
        {
            Thing thing = ThingMaker.MakeThing(def);
            thing.stackCount = count;
            GenSpawn.Spawn(thing, at, map);
        }

        private static void PlantTrees(CoreMap map, int count)
        {
            foreach (IntVec3 c in map.AllCells.Where(x => x.x % 3 == 0 && x.z < 8 && map.thingGrid.ThingsListAt(x).Count == 0 && GenGrid.Standable(x, map)).Take(count).ToList())
            {
                var tree = (Plant)GenSpawn.Spawn(ThingMaker.MakeThing(Def("Plant_TreePoplar")), c, map);
                tree.Growth = 1f;
            }
        }

        /// <summary>A pit house on a map with no tree and no log, everything of it standing but its door.</summary>
        private static (CoreMap, Dwelling, IntVec3) PitHouseWithoutItsDoor()
        {
            var map = new CoreMap(40, 30, TerrainDefOf.Soil);
            DwellingDef def = ShelterKit.Rung("House_Meso");
            Assert.True(def.wallDef?.earthBanked == true, "House_Meso is the earth-banked pit house");
            var house = new Dwelling(def, new CellRect(HouseCorner.x, HouseCorner.z, def.Size.x, def.Size.z), Rot4.North);
            ShelterKit.Compound(map).dwellings.Add(house);
            IntVec3 doorCell = IntVec3.Invalid;
            foreach ((DwellingPartKind kind, IntVec3 cell, Rot4 rot) in house.Parts)
            {
                if (kind == DwellingPartKind.Door)
                {
                    doorCell = cell;
                    continue;
                }
                (ThingDef part, ThingDef? stuff) = DwellingUtility.PartDef(map, house, kind);
                if (part.MadeFromStuff) stuff ??= GenStuff.DefaultStuffFor(part);
                GenSpawn.Spawn(ThingMaker.MakeThing(part, stuff), cell, map, rot);
            }
            Assert.True(doorCell.IsValid, "a pit house has a door");
            return (map, house, doorCell);
        }

        /// <summary>The door's blueprint, laid as the dwelling planner lays one: in <see cref="DwellingUtility.PartDef"/>'s stuff.</summary>
        private static Blueprint PlanDoor(CoreMap map, Dwelling house, IntVec3 cell)
        {
            (ThingDef part, ThingDef? stuff) = DwellingUtility.PartDef(map, house, DwellingPartKind.Door);
            Assert.Same(Door, part);
            var bp = (Blueprint)ThingMaker.MakeThing(GenConstruct.BlueprintDefFor(Door)!);
            bp.stuffToUse = stuff;
            Rot4 rot = house.Parts.First(p => p.Cell == cell).Rot;
            GenSpawn.Spawn(bp, cell, map, rot);
            return bp;
        }

        private static IEnumerable<Blueprint> DoorSites(CoreMap map) =>
            map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint).OfType<Blueprint>().Where(b => ReferenceEquals(b.EntityToBuild, Door));

        [Fact]
        public void The_door_takes_hides_and_cloth_only_as_makeshift_and_keeps_wood_its_default()
        {
            Assert.True(GenStuff.CanMake(Hides, Door));
            Assert.True(GenStuff.CanMake(Cloth, Door));
            Assert.True(MakeshiftStuff.IsMakeshift(Hides, Door));
            Assert.True(MakeshiftStuff.IsMakeshift(Cloth, Door));
            Assert.False(MakeshiftStuff.IsMakeshift(Wood, Door));
            Assert.False(MakeshiftStuff.IsMakeshift(Def("Steel"), Door));
            Assert.Same(Wood, GenStuff.DefaultStuffFor(Door));

            // Hides are nobody else's makeshift: the bed and the research bench take them as any stuff.
            Assert.False(MakeshiftStuff.IsMakeshift(Hides, ConstructionThingDefOf.Bed));

            // Every makeshift category is one the def can be made of at all.
            foreach (ThingDef def in DefDatabase<ThingDef>.AllDefsListForReading.Where(MakeshiftStuff.HasAny))
            {
                Assert.All(def.makeshiftStuffCategories!, c => Assert.Contains(c, def.stuffCategories!));
            }
        }

        [Fact]
        public void A_treeless_band_finishes_its_pit_house_with_a_hide_door_and_no_wood()
        {
            (CoreMap map, Dwelling house, IntVec3 doorCell) = PitHouseWithoutItsDoor();
            Assert.False(ObtainableStuff.WoodCanCome(map, Door));
            Spawn(map, Hides, DoorHides, new IntVec3(5, 0, 5));

            Blueprint planned = PlanDoor(map, house, doorCell);
            Assert.Same(Hides, planned.stuffToUse);

            Pawn builder = NewHuman("Builder");
            builder.skills!.GetSkill(SkillDefOf.Construction)!.Level = 20;
            GenSpawn.Spawn(builder, new IntVec3(6, 0, 6), map);
            RunTicks(4000, builder);

            Thing door = Assert.Single(map.listerThings.ThingsOfDef(Door));
            Assert.Equal(doorCell, door.Position);
            Assert.Same(Hides, door.Stuff);
            Assert.True(house.IsComplete(map), "the pit house stands whole with its hide door");
            Assert.Empty(map.listerThings.ThingsOfDef(Wood));
        }

        [Fact]
        public void Without_hides_the_door_waits_on_wood_as_before()
        {
            (CoreMap map, Dwelling house, IntVec3 doorCell) = PitHouseWithoutItsDoor();
            Assert.Same(Wood, DwellingUtility.PartDef(map, house, DwellingPartKind.Door).Stuff);

            // Hides already owed to a bed are not the door's.
            var bed = (Blueprint)ThingMaker.MakeThing(GenConstruct.BlueprintDefFor(ConstructionThingDefOf.Bed)!);
            bed.stuffToUse = Hides;
            GenSpawn.Spawn(bed, new IntVec3(3, 0, 20), map);
            Spawn(map, Hides, bed.ThingCountNeeded(Hides), new IntVec3(5, 0, 5));
            Assert.Same(Wood, GenStuff.AffordableStuffFor(map, Door));
            _ = doorCell;
        }

        [Fact]
        public void Where_trees_stand_to_fell_loose_hides_and_cloth_do_not_take_the_door_from_wood()
        {
            (CoreMap map, Dwelling house, IntVec3 _) = PitHouseWithoutItsDoor();
            Spawn(map, Hides, DoorHides * 5, new IntVec3(5, 0, 5));
            Spawn(map, Cloth, DoorHides * 5, new IntVec3(6, 0, 5));
            PlantTrees(map, 6);

            Assert.True(ObtainableStuff.WoodCanCome(map, Door));
            Assert.Same(Wood, GenStuff.AffordableStuffFor(map, Door));
            Assert.Same(Wood, DwellingUtility.PartDef(map, house, DwellingPartKind.Door).Stuff);

            // And with logs on hand, wood whatever lies beside them.
            Spawn(map, Wood, Door.CostListCountFor(Wood, Wood), new IntVec3(8, 0, 8));
            Assert.Same(Wood, GenStuff.AffordableStuffFor(map, Door));
        }

        [Fact]
        public void A_wooded_map_still_hangs_steel_or_stone_doors_from_what_lies_on_hand_never_hides()
        {
            var map = new CoreMap(30, 30, TerrainDefOf.Soil);
            PlantTrees(map, 6);
            Spawn(map, Hides, DoorHides * 5, new IntVec3(5, 0, 5));
            Spawn(map, Def("Steel"), Door.CostListCountFor(Def("Steel"), Def("Steel")), new IntVec3(6, 0, 6));
            Assert.Same(Def("Steel"), GenStuff.AffordableStuffFor(map, Door));
        }

        [Fact]
        public void A_door_waiting_on_logs_nobody_can_bring_is_hung_again_in_hides_and_then_left_alone()
        {
            (CoreMap map, Dwelling house, IntVec3 doorCell) = PitHouseWithoutItsDoor();
            Blueprint waiting = PlanDoor(map, house, doorCell);
            Assert.Same(Wood, waiting.stuffToUse);
            Rot4 rot = waiting.Rotation;
            uint shared = Rand.Current.Iterations;

            // Without hides it keeps waiting on wood: nothing churns.
            Assert.Equal(0, SettlementConstructionInitiative.ReplanStalledSites(map));
            Assert.Same(Wood, Assert.Single(DoorSites(map)).stuffToUse);

            Spawn(map, Hides, DoorHides, new IntVec3(5, 0, 5));
            Assert.Equal(1, SettlementConstructionInitiative.ReplanStalledSites(map));
            Blueprint again = Assert.Single(DoorSites(map));
            Assert.Same(Hides, again.stuffToUse);
            Assert.Equal(doorCell, again.Position);
            Assert.Equal(rot, again.Rotation);
            Assert.Equal(0, SettlementConstructionInitiative.ReplanStalledSites(map));
            Assert.Equal(shared, Rand.Current.Iterations);
        }

        [Fact]
        public void A_town_with_cloth_and_no_hides_hangs_a_woven_mat()
        {
            (CoreMap map, Dwelling house, IntVec3 _) = PitHouseWithoutItsDoor();
            Spawn(map, Cloth, Door.CostListCountFor(Cloth, Cloth), new IntVec3(5, 0, 5));
            Assert.Same(Cloth, DwellingUtility.PartDef(map, house, DwellingPartKind.Door).Stuff);

            // With both, whichever it holds more of to spare.
            Spawn(map, Hides, DoorHides * 3, new IntVec3(6, 0, 6));
            Assert.Same(Hides, GenStuff.AffordableStuffFor(map, Door));
        }

        [Fact]
        public void A_hide_door_is_a_worse_door_than_a_wooden_one_and_a_hide_bed_is_no_worse_for_it()
        {
            int wooden = ThingMaker.MakeThing(Door, Wood).MaxHitPoints;
            int hide = ThingMaker.MakeThing(Door, Hides).MaxHitPoints;
            int mat = ThingMaker.MakeThing(Door, Cloth).MaxHitPoints;
            Assert.True(hide > 0 && hide < wooden, "a hide flap " + hide + " against a plank door " + wooden);
            Assert.True(mat > 0 && mat < wooden, "a woven mat " + mat + " against a plank door " + wooden);

            // The flap's weakness is the door's, not the hide's: a hide bed keeps what it had.
            ThingDef bed = ConstructionThingDefOf.Bed;
            Assert.Equal(bed.BaseMaxHitPoints, ThingMaker.MakeThing(bed, Hides).MaxHitPoints);
        }

        [Fact]
        public void A_hide_door_waiting_to_be_hung_takes_spare_metal_as_a_wooden_one_would()
        {
            var map = new CoreMap(30, 30, TerrainDefOf.Soil);
            var bp = (Blueprint)ThingMaker.MakeThing(GenConstruct.BlueprintDefFor(Door)!);
            bp.stuffToUse = Hides;
            GenSpawn.Spawn(bp, new IntVec3(15, 0, 15), map);
            ThingDef steel = Def("Steel");
            Spawn(map, steel, Door.CostListCountFor(steel, steel) * 2, new IntVec3(5, 0, 5));

            Assert.Equal(1, MaterialLadder.UpgradeBlueprints(map));
            Assert.Same(steel, bp.stuffToUse);
        }

        /// <summary>Stored hides are banked, so the ledger's count for a door as for a pit house's bed; a hide door comes
        /// back from a save as a hide door, with its hit points.</summary>
        [Fact]
        public void Ledger_hides_hang_a_treeless_towns_door_and_it_survives_a_save()
        {
            CoreWorld world = WorldGenerator.GenerateWorld(
                "hide-door", 0.3f, OverallRainfall.Normal, OverallTemperature.Normal,
                OverallPopulation.Normal, "HideDoor", 2, soloStart: true);
            Find.World = world;
            Faction faction = world.factions.First();
            int tile = Enumerable.Range(0, world.grid.TilesCount).First(i => !world.grid.Tiles[i].WaterCovered);
            Settlement town = SettlementFounder.Found(world, tile, faction, 20, new RandomStream(113), "Hideflap");
            CoreMap map = town.EnterMap(world);
            var gone = new List<Thing>(map.listerThings.ThingsOfDef(Hides).Concat(map.listerThings.ThingsOfDef(Wood)).Concat(map.listerThings.ThingsOfDef(Cloth)));
            gone.AddRange(map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint));
            gone.AddRange(map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingFrame));
            gone.AddRange(map.listerThings.ThingsInGroup(ThingRequestGroup.HarvestablePlant)
                .Where(t => t is Plant p && ReferenceEquals(p.def.plant?.harvestedThingDef, Wood)));
            foreach (Thing t in gone.Distinct().ToList())
            {
                if (!t.Destroyed) t.Destroy();
            }
            town.SetStoreCount(Hides, 0);
            town.SetStoreCount(Wood, 0);
            town.SetStoreCount(Cloth, 0);

            Assert.False(ObtainableStuff.WoodCanCome(map, Door));
            Assert.Same(Wood, GenStuff.AffordableStuffFor(map, Door));
            town.AddStore(Hides, DoorHides * 2);
            Assert.Same(Hides, GenStuff.AffordableStuffFor(map, Door));

            IntVec3 cell = map.AllCells.First(c => c.x > 5 && c.z > 5 && map.thingGrid.ThingsListAt(c).Count == 0
                && GenGrid.Standable(c, map) && GenConstruct.CanPlaceBlueprintAt(Door, c, map, out _));
            Thing door = GenSpawn.Spawn(ThingMaker.MakeThing(Door, Hides), cell, map);
            door.SetFaction(faction);
            int hitPoints = door.MaxHitPoints;

            string xml = Scribe.SaveToString(world, "world");
            CoreWorld loaded = Scribe.Load<CoreWorld>(xml, "world", out IReadOnlyList<string> errors, Content.Database);
            Assert.Empty(errors);
            Find.World = loaded;
            CoreMap back = loaded.Settlements.Single(s => s.name == "Hideflap").InteriorMap!;
            Thing again = back.thingGrid.ThingsListAt(cell).Single(t => ReferenceEquals(t.def, Door));
            Assert.Same(Hides, again.Stuff);
            Assert.Equal(hitPoints, again.MaxHitPoints);
            Assert.Equal(hitPoints, again.HitPoints);
        }
    }
}
