using System.Collections.Generic;
using System.Linq;

using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Factions;
using SimWorld.Map;
using SimWorld.Sim;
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
    /// A pit house's beds are hides on its earthen bench (<see cref="HideBedding"/>). On the playstyle bench's seed 99,
    /// a nearly treeless map, every pit house was dug and its door hung, and its beds waited as blueprints for logs to
    /// the end of the run: the first age's "half the people under their own roof" stood at 8% on day 180.
    /// </summary>
    [Collection("GlobalDefs")]
    public class HideBeddingTests : ContentTestBase
    {
        private static readonly IntVec3 HouseCorner = new IntVec3(20, 0, 10);
        private static readonly IntVec3 HideCell = new IntVec3(5, 0, 5);

        public HideBeddingTests(CoreContentFixture content) : base(content)
        {
        }

        private static ThingDef Wood => DefDatabase<ThingDef>.GetNamed("WoodLog");

        private static ThingDef Hides => DefDatabase<ThingDef>.GetNamed("Leather_Plain");

        private static int BedHides => ConstructionThingDefOf.Bed.CostListCountFor(Hides, Hides);

        /// <summary>A house of <paramref name="rung"/> raised but for its beds, which wait as blueprints in
        /// <paramref name="bedStuff"/>, on a map with no wood at all.</summary>
        private static (CoreMap, Dwelling) HouseWaitingOnBeds(string rung, ThingDef bedStuff)
        {
            var map = new CoreMap(40, 30, TerrainDefOf.Soil);
            DwellingDef def = ShelterKit.Rung(rung);
            var dwelling = new Dwelling(def, new CellRect(HouseCorner.x, HouseCorner.z, def.Size.x, def.Size.z), Rot4.North);
            ShelterKit.Compound(map).dwellings.Add(dwelling);
            foreach ((DwellingPartKind kind, IntVec3 cell, Rot4 rot) in dwelling.Parts)
            {
                if (kind == DwellingPartKind.Bed)
                {
                    var bp = (Blueprint)ThingMaker.MakeThing(GenConstruct.BlueprintDefFor(ConstructionThingDefOf.Bed)!);
                    bp.stuffToUse = bedStuff;
                    GenSpawn.Spawn(bp, cell, map, rot);
                    continue;
                }
                ThingDef part = kind == DwellingPartKind.Door ? CompoundThingDefOf.Door : (def.wallDef ?? ConstructionThingDefOf.Wall);
                GenSpawn.Spawn(ThingMaker.MakeThing(part, part.MadeFromStuff ? Wood : null), cell, map, rot);
            }
            return (map, dwelling);
        }

        private static void SpawnHides(CoreMap map, int count)
        {
            Thing hides = ThingMaker.MakeThing(Hides);
            hides.stackCount = count;
            GenSpawn.Spawn(hides, HideCell, map);
        }

        private static List<Blueprint> BedSites(CoreMap map, Dwelling d) =>
            d.Spots(DwellingPartKind.Bed).SelectMany(c => map.thingGrid.ThingsListAt(c).OfType<Blueprint>()).ToList();

        [Fact]
        public void A_pit_house_bed_waiting_on_timber_is_planned_again_in_the_hides_the_town_holds()
        {
            (CoreMap map, Dwelling house) = HouseWaitingOnBeds("House_Meso", Wood);
            int beds = BedSites(map, house).Count;
            Assert.True(beds >= 2);
            SpawnHides(map, BedHides * beds);
            uint shared = Rand.Current.Iterations;

            Assert.Equal(beds, SettlementConstructionInitiative.ReplanStalledSites(map));

            List<Blueprint> again = BedSites(map, house);
            Assert.Equal(beds, again.Count);
            Assert.All(again, bp => Assert.Same(Hides, bp.stuffToUse));
            Assert.All(again, bp => Assert.Same(ConstructionThingDefOf.Bed, bp.EntityToBuild));
            Assert.Equal(shared, Rand.Current.Iterations);

            // Once laid in hides, nothing churns.
            Assert.Equal(0, SettlementConstructionInitiative.ReplanStalledSites(map));
        }

        [Fact]
        public void Hides_go_only_as_far_as_they_reach_and_a_town_without_them_still_waits_for_wood()
        {
            (CoreMap map, Dwelling house) = HouseWaitingOnBeds("House_Meso", Wood);
            Assert.Equal(0, SettlementConstructionInitiative.ReplanStalledSites(map));
            Assert.All(BedSites(map, house), bp => Assert.Same(Wood, bp.stuffToUse));

            // One bed's worth lays one bed, not every bed the house wants: a bed is not free.
            SpawnHides(map, BedHides);
            Assert.Equal(1, SettlementConstructionInitiative.ReplanStalledSites(map));
            Assert.Equal(1, BedSites(map, house).Count(bp => ReferenceEquals(bp.stuffToUse, Hides)));
            Assert.Equal(0, SettlementConstructionInitiative.ReplanStalledSites(map));
        }

        [Fact]
        public void A_windbreak_hut_bed_takes_no_hides_first()
        {
            (CoreMap map, Dwelling hut) = HouseWaitingOnBeds("House_Paleo", Wood);
            Assert.Same(Wood, DwellingUtility.PartDef(map, hut, DwellingPartKind.Bed).Stuff);
            Assert.Null(HideBedding.StuffForStalledBed(map, BedSites(map, hut)[0], ConstructionThingDefOf.Bed, Wood));
            SpawnHides(map, BedHides * 10);
            Assert.Null(HideBedding.StuffForStalledBed(map, BedSites(map, hut)[0], ConstructionThingDefOf.Bed, Wood));
        }

        [Fact]
        public void A_new_pit_house_bed_is_planned_in_hides_when_held_and_in_wood_when_not()
        {
            var map = new CoreMap(40, 30, TerrainDefOf.Soil);
            DwellingDef def = ShelterKit.Rung("House_Meso");
            var house = new Dwelling(def, new CellRect(HouseCorner.x, HouseCorner.z, def.Size.x, def.Size.z), Rot4.North);
            ShelterKit.Compound(map).dwellings.Add(house);

            Assert.Same(Wood, DwellingUtility.PartDef(map, house, DwellingPartKind.Bed).Stuff);
            SpawnHides(map, BedHides);
            Assert.Same(Hides, DwellingUtility.PartDef(map, house, DwellingPartKind.Bed).Stuff);
        }

        /// <summary>Stored hides are banked (<see cref="Economy.SettlementStockInitiative"/>), so the ledger's count as
        /// held for a pit house's bed; a bed anywhere else takes hides only as it takes any stuff, from what lies on
        /// hand, so banked hides leave the dormitory's beds to wood. A hide bed comes back from a save as hides.</summary>
        [Fact]
        public void Ledger_hides_lay_a_pit_house_bed_and_no_other_and_survive_a_save()
        {
            CoreWorld world = WorldGenerator.GenerateWorld(
                "hide-bedding", 0.3f, OverallRainfall.Normal, OverallTemperature.Normal,
                OverallPopulation.Normal, "HideBedding", 2, soloStart: true);
            Find.World = world;
            Faction faction = world.factions.First();
            int tile = Enumerable.Range(0, world.grid.TilesCount).First(i => !world.grid.Tiles[i].WaterCovered);
            Settlement town = SettlementFounder.Found(world, tile, faction, 20, new RandomStream(91), "Hidegard");
            CoreMap map = town.EnterMap(world);
            foreach (Thing t in map.listerThings.ThingsOfDef(Hides).Concat(map.listerThings.ThingsOfDef(Wood)).ToList()) t.Destroy();
            foreach (Thing site in map.listerThings.ThingsInGroup(ThingRequestGroup.Blueprint)
                .Concat(map.listerThings.ThingsInGroup(ThingRequestGroup.BuildingFrame)).ToList()) site.Destroy();
            town.SetStoreCount(Hides, 0);
            town.SetStoreCount(Wood, 0);

            ThingDef bed = ConstructionThingDefOf.Bed;
            Assert.False(HideBedding.Holds(map, bed, Hides));
            town.AddStore(Hides, BedHides * 2);
            Assert.True(HideBedding.Holds(map, bed, Hides));

            IntVec3 Open(int minX) => map.AllCells.First(c => c.x >= minX && c.z > 2 && c.z < map.Size.z - 3
                && map.thingGrid.ThingsListAt(c).Count == 0 && GenGrid.Standable(c, map)
                && GenConstruct.CanPlaceBlueprintAt(bed, c, map, out _)
                && (map.settlementCompound == null || !map.settlementCompound.Interior.Contains(c)));
            IntVec3 inHouse = Open(map.Size.x / 2);
            IntVec3 dorm = Open(5);
            Assert.True(System.Math.Abs(inHouse.x - dorm.x) > 8);
            DwellingDef meso = ShelterKit.Rung("House_Meso");
            ShelterKit.Compound(map).dwellings.Add(new Dwelling(meso, new CellRect(inHouse.x - 1, inHouse.z - 1, meso.Size.x, meso.Size.z), Rot4.North));
            Blueprint Plan(IntVec3 c)
            {
                var bp = (Blueprint)ThingMaker.MakeThing(GenConstruct.BlueprintDefFor(bed)!);
                bp.stuffToUse = Wood;
                GenSpawn.Spawn(bp, c, map);
                return bp;
            }
            Plan(inHouse);
            Plan(dorm);

            SettlementConstructionInitiative.ReplanStalledSites(map);
            Assert.Same(Hides, map.thingGrid.ThingsListAt(inHouse).OfType<Blueprint>().Single().stuffToUse);
            Assert.NotSame(Hides, map.thingGrid.ThingsListAt(dorm).OfType<Blueprint>().Single().stuffToUse);

            string xml = Scribe.SaveToString(world, "world");
            CoreWorld loaded = Scribe.Load<CoreWorld>(xml, "world", out IReadOnlyList<string> errors, Content.Database);
            Assert.Empty(errors);
            Find.World = loaded;
            CoreMap back = loaded.Settlements.Single(s => s.name == "Hidegard").InteriorMap!;
            Blueprint again = back.thingGrid.ThingsListAt(inHouse).OfType<Blueprint>().Single();
            Assert.Same(Hides, again.stuffToUse);
            Assert.Equal(BedHides, again.ThingCountNeeded(Hides));
            Assert.True(HideBedding.IsEarthBanked(DwellingUtility.DwellingAt(back, inHouse)!));
        }
    }
}
