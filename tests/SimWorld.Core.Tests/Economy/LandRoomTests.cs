using System.Linq;

using SimWorld.Building;
using SimWorld.Defs;
using SimWorld.Economy;
using SimWorld.Factions;
using SimWorld.Farming;
using SimWorld.Map;
using SimWorld.Pawns;
using SimWorld.Research;
using SimWorld.Sim;
using SimWorld.Tests.Content;
using SimWorld.Things;
using SimWorld.World;
using SimWorld.World.Gen;

using Xunit;

using CoreMap = SimWorld.Map.Map;
using CoreWorld = SimWorld.World.World;
using IntVec3 = SimWorld.Map.IntVec3;

namespace SimWorld.Tests.Economy
{
    /// <summary>
    /// The land check (<see cref="LandRoom"/>): a farming town that has put all the ground it can reach under its field
    /// has fewer children and keeps fewer of the wanderers who pass, and a town with room is untouched. Real farming
    /// towns that ran out of land married later and sent the young away; they did not stop having children. So the
    /// brake is mild and never a cap, it is off in the foraging age and after the Medieval one, and channels being dug
    /// count as land on its way. Pinned as behaviour (room or none, which age, digging or not), not as the figures.
    /// </summary>
    [Collection("GlobalDefs")]
    public class LandRoomTests : ContentTestBase
    {
        public LandRoomTests(CoreContentFixture content) : base(content)
        {
            Find.God = new global::SimWorld.God.GodManager();
            Find.FamilyManager = new FamilyManager();
            NameUseChecker.Clear();
        }

        private static void SeedForSetup(ResearchProjectDef project)
        {
            if (project.IsFinished) return;
            if (project.prerequisites != null) foreach (ResearchProjectDef p in project.prerequisites) SeedForSetup(p);
            if (project.hiddenPrerequisites != null) foreach (ResearchProjectDef p in project.hiddenPrerequisites) SeedForSetup(p);
            Find.ResearchManager.SetProjectFinishedForSetup(project);
        }

        /// <summary>History moves past the foraging age: the town farms.</summary>
        private static void FarmingTown()
        {
            foreach (ResearchProjectDef p in DefDatabase<EraDef>.GetNamed("SticksAndStones").Projects) SeedForSetup(p);
            Assert.False(TownIntake.ForagersShare(), "the town is past the first age");
        }

        private static int day = 1;

        /// <summary>A new game day, so the once-a-day reading is taken afresh.</summary>
        private static void NextDay() => Find.TickManager.DebugSetTicksGame((day++ + 10) * GenDate.TicksPerDay);

        /// <summary>A founded town of twenty on its own map.</summary>
        private static (Settlement Town, CoreMap Map) Town()
        {
            CoreWorld world = WorldGenerator.GenerateWorld(
                "land-room", 0.3f, OverallRainfall.Normal, OverallTemperature.Normal,
                OverallPopulation.Normal, "LandRoom", 2, soloStart: true);
            Find.World = world;
            Faction faction = world.factions.First();
            int tile = Enumerable.Range(0, world.grid.TilesCount).First(i => !world.grid.Tiles[i].WaterCovered);
            Settlement town = SettlementFounder.Found(world, tile, faction, 20, new RandomStream(91), "Hemmed");
            CoreMap map = town.EnterMap(world);
            NextDay();
            return (town, map);
        }

        /// <summary>
        /// The map hemmed in: sand everywhere but one patch of soil, all of it under the food field and smaller than
        /// the field the town wants, as on seed 99 once the field had taken the last of the good ground.
        /// </summary>
        private static void HemIn(Settlement town, CoreMap map)
        {
            foreach (IntVec3 c in map.AllCells) map.terrainGrid.SetTerrain(c, TerrainDefOf.Sand);
            foreach (Zone zone in map.zoneManager.AllZones.ToList()) map.zoneManager.DeregisterZone(zone);
            var patch = new SimWorld.Map.CellRect(map.Size.x / 2 - 3, map.Size.z / 2 - 3, 6, 6);
            Zone_Growing field = NewField(map);
            foreach (IntVec3 c in patch.Cells)
            {
                map.terrainGrid.SetTerrain(c, TerrainDefOf.Soil);
                if (map.zoneManager.ZoneAt(c) == null) map.zoneManager.AddCell(field, c);
            }
            Assert.True(FarmingInitiative.FieldCellsWantedFor(town, map) > patch.Area, "twenty people want more than 36 cells of field");
            NextDay();
        }

        private static Zone_Growing NewField(CoreMap map)
        {
            var field = new Zone_Growing { label = FarmingInitiative.FieldLabel, plantDefToGrow = DefDatabase<ThingDef>.GetNamed("Plant_Rice") };
            map.zoneManager.RegisterZone(field);
            return field;
        }

        /// <summary>Soil everywhere: more ground than the town will ever need.</summary>
        private static void OpenUp(CoreMap map)
        {
            foreach (IntVec3 c in map.AllCells) map.terrainGrid.SetTerrain(c, TerrainDefOf.Soil);
            NextDay();
        }

        [Fact]
        public void The_factor_is_one_with_room_to_spare_mild_with_none_and_moves_in_proportion_between()
        {
            Assert.InRange(LandRoom.NoRoomBirthFactor, 0.5f, 0.95f);
            Assert.InRange(LandRoom.NoRoomSettleFactor, 0.25f, 0.95f);
            Assert.True(LandRoom.RoomForGrowth > 1f);

            Assert.Equal(1f, LandRoom.Factor(LandRoom.RoomForGrowth, LandRoom.NoRoomBirthFactor));
            Assert.Equal(1f, LandRoom.Factor(float.PositiveInfinity, LandRoom.NoRoomBirthFactor));
            Assert.Equal(1f, LandRoom.Factor(float.NaN, LandRoom.NoRoomBirthFactor));
            Assert.Equal(LandRoom.NoRoomBirthFactor, LandRoom.Factor(1f, LandRoom.NoRoomBirthFactor), 5);
            // Short of even the field it has: the same mild floor, never lower.
            Assert.Equal(LandRoom.NoRoomBirthFactor, LandRoom.Factor(0f, LandRoom.NoRoomBirthFactor), 5);
            float between = LandRoom.Factor((1f + LandRoom.RoomForGrowth) / 2f, LandRoom.NoRoomBirthFactor);
            Assert.True(LandRoom.NoRoomBirthFactor < between && between < 1f);
        }

        [Fact]
        public void A_farming_town_with_no_free_ground_has_fewer_births_and_keeps_fewer_wanderers_and_one_with_room_is_untouched()
        {
            (Settlement town, CoreMap map) = Town();
            FarmingTown();
            HemIn(town, map);

            Assert.True(LandRoom.Room(town) < 1.01f, "the field holds every cell of ground there is: " + LandRoom.Room(town));
            Assert.Equal(LandRoom.NoRoomBirthFactor, LandRoom.BirthFactor(town), 3);
            Assert.Equal(LandRoom.NoRoomSettleFactor, LandRoom.SettleFactor(town), 3);
            float hemmedStay = TownIntake.WandererStayChance(town);

            OpenUp(map);
            Assert.True(LandRoom.Room(town) > LandRoom.RoomForGrowth);
            Assert.Equal(1f, LandRoom.BirthFactor(town));
            Assert.Equal(1f, LandRoom.SettleFactor(town));
            float openStay = TownIntake.WandererStayChance(town);
            Assert.True(openStay > 0f);
            // The stores are the same both days; only the land changed, and the wanderer reads it.
            Assert.Equal(openStay * LandRoom.NoRoomSettleFactor, hemmedStay, 3);
        }

        [Fact]
        public void A_foraging_band_reads_no_land_check_however_little_ground_it_has()
        {
            (Settlement town, CoreMap map) = Town();
            HemIn(town, map);
            Assert.True(TownIntake.ForagersShare(), "a new game is a foraging band");
            Assert.False(LandRoom.LandBoundAge());
            Assert.Equal(1f, LandRoom.BirthFactor(town));
            Assert.Equal(1f, LandRoom.SettleFactor(town));

            FarmingTown();
            Assert.True(LandRoom.LandBoundAge());
            Assert.True(LandRoom.BirthFactor(town) < 1f);
            // A town with no map, and no town at all, read as having room.
            Assert.Equal(1f, LandRoom.BirthFactor(null));
            Assert.Equal(1f, LandRoom.SettleFactor(new Settlement(WorldObjectDefOf.Settlement, 7, null, "Unopened", 0)));
        }

        [Fact]
        public void Channels_being_dug_count_as_land_on_its_way()
        {
            (Settlement town, CoreMap map) = Town();
            FarmingTown();
            HemIn(town, map);
            Assert.True(LandRoom.BirthFactor(town) < 1f);

            Find.ResearchManager.FinishProject(IrrigationDefOf.Irrigation);
            ThingDef blueprint = GenConstruct.BlueprintDefFor(IrrigationDefOf.IrrigationChannel)!;
            GenSpawn.Spawn(ThingMaker.MakeThing(blueprint), new IntVec3(2, 0, 2), map);
            Assert.NotEmpty(IrrigationWorks.PlannedChannels(map));
            NextDay();

            Assert.Equal(1f, LandRoom.BirthFactor(town));
            Assert.Equal(1f, LandRoom.SettleFactor(town));
        }
    }
}
