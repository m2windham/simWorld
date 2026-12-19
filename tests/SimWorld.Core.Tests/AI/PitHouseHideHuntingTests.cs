using SimWorld.AI;
using SimWorld.Building;
using SimWorld.Crafting;
using SimWorld.Defs;
using SimWorld.Map;
using SimWorld.Tests.Building;
using SimWorld.Tests.Content;
using SimWorld.Things;

using Xunit;

using CoreMap = SimWorld.Map.Map;

namespace SimWorld.Tests.AI
{
    /// <summary>
    /// A band whose pit houses wait on logs it cannot get goes out for hides to bed them down
    /// (<see cref="LeatherHunting.BeddingWanted"/>). Round 4's seed 99 hands-off town had its pit houses dug by day 60
    /// and still slept 2 of 27 under its own roof on day 180: its beds waited on wood the treeless land never gave, and
    /// nobody hunted for the hides that bed a pit house (<see cref="HideBedding"/>).
    /// </summary>
    [Collection("GlobalDefs")]
    public class PitHouseHideHuntingTests : ContentTestBase
    {
        private static readonly IntVec3 HouseCorner = new IntVec3(20, 0, 10);

        public PitHouseHideHuntingTests(CoreContentFixture content) : base(content)
        {
        }

        private static ThingDef Wood => DefDatabase<ThingDef>.GetNamed("WoodLog");

        private static ThingDef Hides => DefDatabase<ThingDef>.GetNamed("Leather_Plain");

        private static int BedHides => ConstructionThingDefOf.Bed.CostListCountFor(Hides, Hides);

        /// <summary>A house of <paramref name="rung"/> raised but for its beds, which wait as wood blueprints, on a map
        /// with no wood at all. Returns how many beds wait.</summary>
        private static int HouseWaitingOnBeds(CoreMap map, string rung)
        {
            DwellingDef def = ShelterKit.Rung(rung);
            var dwelling = new Dwelling(def, new CellRect(HouseCorner.x, HouseCorner.z, def.Size.x, def.Size.z), Rot4.North);
            ShelterKit.Compound(map).dwellings.Add(dwelling);
            int beds = 0;
            foreach ((DwellingPartKind kind, IntVec3 cell, Rot4 rot) in dwelling.Parts)
            {
                if (kind == DwellingPartKind.Bed)
                {
                    var bp = (Blueprint)ThingMaker.MakeThing(GenConstruct.BlueprintDefFor(ConstructionThingDefOf.Bed)!);
                    bp.stuffToUse = Wood;
                    GenSpawn.Spawn(bp, cell, map, rot);
                    beds++;
                    continue;
                }
                ThingDef part = kind == DwellingPartKind.Door ? CompoundThingDefOf.Door : (def.wallDef ?? ConstructionThingDefOf.Wall);
                GenSpawn.Spawn(ThingMaker.MakeThing(part, part.MadeFromStuff ? Wood : null), cell, map, rot);
            }
            return beds;
        }

        [Fact]
        public void A_treeless_band_hunts_for_the_hides_its_pit_house_beds_wait_for_and_stops_when_it_holds_them()
        {
            var map = new CoreMap(40, 30, TerrainDefOf.Soil);
            int beds = HouseWaitingOnBeds(map, "House_Meso");
            Assert.True(beds >= 2);

            Assert.Equal(beds * BedHides, LeatherHunting.BeddingWanted(map));
            Assert.True(LeatherHunting.WantsLeather(map));

            Thing hides = ThingMaker.MakeThing(Hides);
            hides.stackCount = beds * BedHides;
            GenSpawn.Spawn(hides, new IntVec3(5, 0, 5), map);
            Assert.False(LeatherHunting.WantsLeather(map));
        }

        [Fact]
        public void A_band_whose_wood_can_come_or_whose_house_is_not_dug_does_not_hunt_for_bedding()
        {
            var wooded = new CoreMap(40, 30, TerrainDefOf.Soil);
            int beds = HouseWaitingOnBeds(wooded, "House_Meso");
            Thing logs = ThingMaker.MakeThing(Wood);
            logs.stackCount = Wood.stackLimit;
            GenSpawn.Spawn(logs, new IntVec3(5, 0, 5), wooded);
            Assert.True(beds > 0 && ObtainableStuff.WoodCanCome(wooded, ConstructionThingDefOf.Bed));
            Assert.Equal(0, LeatherHunting.BeddingWanted(wooded));

            var hut = new CoreMap(40, 30, TerrainDefOf.Soil);
            HouseWaitingOnBeds(hut, "House_Paleo");
            Assert.Equal(0, LeatherHunting.BeddingWanted(hut));
        }
    }
}
